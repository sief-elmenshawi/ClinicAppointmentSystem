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
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _email;
    private readonly ISmsSender _sms;
    private readonly IClinicClock _clock;
    private readonly ILogger<OutboxProcessor> _logger;
    private readonly IRealtimeNotifier? _realtime;

    public OutboxProcessor(
        ApplicationDbContext db,
        IEmailService email,
        ISmsSender sms,
        IClinicClock clock,
        ILogger<OutboxProcessor> logger,
        IRealtimeNotifier? realtime = null)
    {
        _db = db;
        _email = email;
        _sms = sms;
        _clock = clock;
        _logger = logger;
        _realtime = realtime;
    }

    [Hangfire.DisableConcurrentExecution(timeoutInSeconds: 60)]
    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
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
                ClinicMetrics.OutboxMessagesProcessed.Add(1);
            }
            catch (Exception ex)
            {
                message.Attempts++;
                message.Error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                ClinicMetrics.OutboxMessagesFailed.Add(1);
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
                    var text = $"New appointment: {payload.PatientName} on {payload.AppointmentDateTime:g}";
                    await EnsureDoctorNotificationAsync(
                        doctor.Id, doctor.ApplicationUserId, apptId, "NewBooking", text, cancellationToken);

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

                var appt = await _db.Appointments.AsNoTracking()
                    .Include(a => a.Patient)
                    .FirstOrDefaultAsync(a => a.Id == payload.AppointmentId, cancellationToken);
                if (appt is not null)
                {
                    await EnsurePatientNotificationAsync(
                        appt.PatientId,
                        appt.Patient.ApplicationUserId,
                        appt.Id,
                        "BookingConfirmed",
                        $"Your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:g} is confirmed.",
                        cancellationToken);
                }

                await _email.SendAsync(payload.PatientEmail, "Appointment Confirmed",
                    $"Dear {payload.PatientName}, your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f} has been confirmed.");
                break;
            }
            case OutboxMessageTypes.AppointmentRescheduled:
            {
                var payload = JsonSerializer.Deserialize<AppointmentRescheduledOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid AppointmentRescheduled outbox payload.");

                var doctorUserId = await _db.Doctors.AsNoTracking()
                    .Where(d => d.Id == payload.DoctorId)
                    .Select(d => d.ApplicationUserId)
                    .FirstOrDefaultAsync(cancellationToken);

                await EnsureDoctorNotificationAsync(
                    payload.DoctorId,
                    doctorUserId,
                    payload.AppointmentId,
                    "BookingRescheduled",
                    $"Appointment rescheduled by {payload.PatientName} from {payload.OldDateTime:g} to {payload.NewDateTime:g} (pending reconfirmation).",
                    cancellationToken);
                break;
            }
            case OutboxMessageTypes.AppointmentCancelled:
            {
                var payload = JsonSerializer.Deserialize<AppointmentCancelledOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid AppointmentCancelled outbox payload.");

                var doctorUserId = await _db.Doctors.AsNoTracking()
                    .Where(d => d.Id == payload.DoctorId)
                    .Select(d => d.ApplicationUserId)
                    .FirstOrDefaultAsync(cancellationToken);

                await EnsureDoctorNotificationAsync(
                    payload.DoctorId,
                    doctorUserId,
                    payload.AppointmentId,
                    "BookingCancelled",
                    $"Appointment on {payload.AppointmentDateTime:g} ({payload.PatientName}) was cancelled: {payload.Reason}.",
                    cancellationToken);

                var patientUserId = await _db.Patients.AsNoTracking()
                    .Where(p => p.Id == payload.PatientId)
                    .Select(p => p.ApplicationUserId)
                    .FirstOrDefaultAsync(cancellationToken);

                await EnsurePatientNotificationAsync(
                    payload.PatientId,
                    patientUserId,
                    payload.AppointmentId,
                    "BookingCancelled",
                    $"Your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:g} was cancelled.",
                    cancellationToken);

                if (!string.IsNullOrWhiteSpace(payload.PatientEmail))
                {
                    await _email.SendAsync(payload.PatientEmail, "Appointment Cancelled",
                        $"Dear {payload.PatientName}, your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f} has been cancelled ({payload.Reason}).");
                }
                break;
            }
            case OutboxMessageTypes.AppointmentReminder:
            {
                var payload = JsonSerializer.Deserialize<AppointmentReminderOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid AppointmentReminder outbox payload.");

                var patientUserId = await _db.Patients.AsNoTracking()
                    .Where(p => p.Id == payload.PatientId)
                    .Select(p => p.ApplicationUserId)
                    .FirstOrDefaultAsync(cancellationToken);

                await EnsurePatientNotificationAsync(
                    payload.PatientId,
                    patientUserId,
                    payload.AppointmentId,
                    "Reminder",
                    $"Reminder: you have an appointment with {payload.DoctorName} on {payload.AppointmentDateTime:g}.",
                    cancellationToken);

                if (!string.IsNullOrWhiteSpace(payload.PatientEmail))
                {
                    await _email.SendAsync(payload.PatientEmail, "Appointment Reminder",
                        $"Dear {payload.PatientName}, this is a reminder for your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f}.");
                }
                break;
            }
            case OutboxMessageTypes.EmailVerification:
            {
                var payload = JsonSerializer.Deserialize<EmailVerificationOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid EmailVerification outbox payload.");

                await _email.SendAsync(payload.Email, "Confirm your email",
                    $"Hello {payload.FullName}, use the following confirmation token for userId={payload.UserId}: {payload.Token}");
                break;
            }
            case OutboxMessageTypes.PasswordReset:
            {
                var payload = JsonSerializer.Deserialize<PasswordResetOutbox>(message.Payload)
                    ?? throw new InvalidOperationException("Invalid PasswordReset outbox payload.");

                await _email.SendAsync(payload.Email, "Reset your password",
                    $"Use the following password reset token: {payload.Token}");
                break;
            }
            default:
                _logger.LogWarning("Unknown outbox message type {Type}", message.Type);
                break;
        }
    }

    private async Task EnsureDoctorNotificationAsync(
        int doctorId, string? doctorUserId, int? appointmentId, string type, string text, CancellationToken cancellationToken)
    {
        var exists = await _db.Notifications.AnyAsync(
            n => n.DoctorId == doctorId && n.AppointmentId == appointmentId && n.Type == type,
            cancellationToken);

        if (!exists)
        {
            var notification = new Notification
            {
                DoctorId = doctorId,
                AppointmentId = appointmentId,
                Type = type,
                Message = text
            };
            _db.Notifications.Add(notification);
            await _db.SaveChangesAsync(cancellationToken);

            if (_realtime is not null && !string.IsNullOrWhiteSpace(doctorUserId))
            {
                await _realtime.NotifyUserAsync(doctorUserId, "NotificationReceived", new
                {
                    notification.Id,
                    notification.Type,
                    notification.Message,
                    notification.AppointmentId,
                    notification.CreatedAt
                }, cancellationToken);
            }
        }
    }

    private async Task EnsurePatientNotificationAsync(
        int patientId, string? patientUserId, int? appointmentId, string type, string text, CancellationToken cancellationToken)
    {
        var exists = await _db.Notifications.AnyAsync(
            n => n.PatientId == patientId && n.AppointmentId == appointmentId && n.Type == type,
            cancellationToken);

        if (!exists)
        {
            var notification = new Notification
            {
                PatientId = patientId,
                AppointmentId = appointmentId,
                Type = type,
                Message = text
            };
            _db.Notifications.Add(notification);
            await _db.SaveChangesAsync(cancellationToken);

            if (_realtime is not null && !string.IsNullOrWhiteSpace(patientUserId))
            {
                await _realtime.NotifyUserAsync(patientUserId, "NotificationReceived", new
                {
                    notification.Id,
                    notification.Type,
                    notification.Message,
                    notification.AppointmentId,
                    notification.CreatedAt
                }, cancellationToken);
            }
        }
    }
}
