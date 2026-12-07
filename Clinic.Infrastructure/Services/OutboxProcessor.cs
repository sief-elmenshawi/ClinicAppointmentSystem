using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clinic.Infrastructure.Services;

public class OutboxProcessor : IOutboxProcessor
{
    private static readonly SemaphoreSlim ProcessLock = new(1, 1);

    private readonly ApplicationDbContext _db;
    private readonly IEmailService _email;
    private readonly ISmsSender _sms;
    private readonly IClinicClock _clock;
    private readonly ILogger<OutboxProcessor> _logger;

    public OutboxProcessor(
        ApplicationDbContext db,
        IEmailService email,
        ISmsSender sms,
        IClinicClock clock,
        ILogger<OutboxProcessor> logger)
    {
        _db = db;
        _email = email;
        _sms = sms;
        _clock = clock;
        _logger = logger;
    }

    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        if (!await ProcessLock.WaitAsync(0, cancellationToken))
            return;

        try
        {
            if (_db.Database.IsSqlServer())
            {
                await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
                var messages = await _db.OutboxMessages
                    .FromSqlRaw(
                        "SELECT TOP (50) * FROM OutboxMessages WITH (UPDLOCK, READPAST) " +
                        "WHERE ProcessedOnUtc IS NULL AND Attempts < 10 " +
                        "ORDER BY OccurredOnUtc")
                    .ToListAsync(cancellationToken);

                await ProcessBatchAsync(messages, cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            else
            {
                var messages = await _db.OutboxMessages
                    .Where(m => m.ProcessedOnUtc == null && m.Attempts < 10)
                    .OrderBy(m => m.OccurredOnUtc)
                    .Take(50)
                    .ToListAsync(cancellationToken);

                await ProcessBatchAsync(messages, cancellationToken);
            }
        }
        finally
        {
            ProcessLock.Release();
        }
    }

    private async Task ProcessBatchAsync(List<OutboxMessage> messages, CancellationToken cancellationToken)
    {
        if (messages.Count == 0)
            return;

        foreach (var message in messages)
        {
            try
            {
                await DispatchAsync(message, cancellationToken);
                message.ProcessedOnUtc = _clock.UtcNow;
                message.Error = null;
            }
            catch (Exception ex)
            {
                message.Attempts++;
                message.Error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                _logger.LogError(ex, "Failed to process outbox message {MessageId} ({Type}) attempt {Attempts}",
                    message.Id, message.Type, message.Attempts);
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task DispatchAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        switch (message.Type)
        {
            case OutboxMessageTypes.AppointmentCreated:
            {
                var payload = JsonSerializer.Deserialize<AppointmentCreatedOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid AppointmentCreated outbox payload.");

                var doctor = await _db.Doctors.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == payload.DoctorId, cancellationToken);

                if (doctor is not null)
                {
                    int? apptId = payload.AppointmentId == 0 ? null : payload.AppointmentId;
                    await EnsureNotificationAsync(
                        doctor.Id,
                        apptId,
                        "NewBooking",
                        $"New appointment: {payload.PatientName} on {payload.AppointmentDateTime:g}",
                        cancellationToken);

                    if (!string.IsNullOrWhiteSpace(doctor.PhoneNumber))
                    {
                        var smsText = $"New appointment booked for {payload.AppointmentDateTime:g}.";
                        try
                        {
                            await _sms.SendAsync(doctor.PhoneNumber, smsText);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex,
                                "SMS delivery failed for doctor {DoctorId} on appointment {AppointmentId}; enqueuing independent SMS retry.",
                                doctor.Id, payload.AppointmentId);

                            _db.OutboxMessages.Add(new OutboxMessage
                            {
                                Type = OutboxMessageTypes.SendDoctorSms,
                                Payload = JsonSerializer.Serialize(new SendDoctorSmsOutbox(
                                    doctor.Id, apptId, doctor.PhoneNumber, smsText))
                            });
                        }
                    }
                }

                await _email.SendAsync(payload.PatientEmail, "Appointment Confirmation",
                    $"Dear {payload.PatientName}, your appointment is scheduled for {payload.AppointmentDateTime:f}.");
                break;
            }
            case OutboxMessageTypes.SendDoctorSms:
            {
                var payload = JsonSerializer.Deserialize<SendDoctorSmsOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid SendDoctorSms outbox payload.");
                await _sms.SendAsync(payload.PhoneNumber, payload.Message);
                break;
            }
            case OutboxMessageTypes.AppointmentConfirmed:
            {
                var payload = JsonSerializer.Deserialize<AppointmentConfirmedOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid AppointmentConfirmed outbox payload.");

                await _email.SendAsync(payload.PatientEmail, "Appointment Confirmed",
                    $"Dear {payload.PatientName}, your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f} has been confirmed.");
                break;
            }
            case OutboxMessageTypes.AppointmentRescheduled:
            {
                var payload = JsonSerializer.Deserialize<AppointmentRescheduledOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid AppointmentRescheduled outbox payload.");

                await EnsureNotificationAsync(
                    payload.DoctorId,
                    payload.AppointmentId,
                    "BookingRescheduled",
                    $"Appointment rescheduled by {payload.PatientName} from {payload.OldDateTime:g} to {payload.NewDateTime:g} (pending reconfirmation).",
                    cancellationToken);
                break;
            }
            default:
                _logger.LogWarning("Unknown outbox message type {Type}", message.Type);
                break;
        }
    }

    private async Task EnsureNotificationAsync(
        int doctorId, int? appointmentId, string type, string text, CancellationToken cancellationToken)
    {
        var exists = await _db.Notifications.AnyAsync(
            n => n.DoctorId == doctorId && n.AppointmentId == appointmentId && n.Type == type,
            cancellationToken);

        if (!exists)
        {
            _db.Notifications.Add(new Notification
            {
                DoctorId = doctorId,
                AppointmentId = appointmentId,
                Type = type,
                Message = text
            });
            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
