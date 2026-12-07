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
            await tx.CommitAsync(CancellationToken.None);
        }
        else if (_db.Database.IsNpgsql())
        {
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
            var messages = await _db.OutboxMessages
                .FromSqlRaw(
                    "SELECT * FROM \"OutboxMessages\" " +
                    "WHERE \"ProcessedOnUtc\" IS NULL AND \"Attempts\" < 10 " +
                    "ORDER BY \"OccurredOnUtc\" " +
                    "LIMIT 50 FOR UPDATE SKIP LOCKED")
                .ToListAsync(cancellationToken);

            await ProcessBatchAsync(messages, cancellationToken);
            await tx.CommitAsync(CancellationToken.None);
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

        var batchContext = await BuildBatchContextAsync(messages, cancellationToken);
        var realtimeDispatches = new List<(string UserId, Notification Notification)>();

        foreach (var message in messages)
        {
            var pendingNotifications = new List<(Notification Notification, string? TargetUserId)>();
            var pendingOutboxMessages = new List<OutboxMessage>();
            try
            {
                await DispatchAsync(message, batchContext, pendingNotifications, pendingOutboxMessages, cancellationToken);

                foreach (var (notification, targetUserId) in pendingNotifications)
                {
                    _db.Notifications.Add(notification);
                    if (!string.IsNullOrWhiteSpace(targetUserId))
                        realtimeDispatches.Add((targetUserId, notification));
                }

                if (pendingOutboxMessages.Count > 0)
                    _db.OutboxMessages.AddRange(pendingOutboxMessages);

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

        await _db.SaveChangesAsync(CancellationToken.None);

        if (_realtime is not null)
        {
            foreach (var (userId, notification) in realtimeDispatches)
            {
                await _realtime.NotifyUserAsync(userId, "NotificationReceived", new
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

    private async Task<BatchContext> BuildBatchContextAsync(
        List<OutboxMessage> messages, CancellationToken cancellationToken)
    {
        var doctorIds = new HashSet<int>();
        var patientIds = new HashSet<int>();
        var confirmedApptIds = new HashSet<int>();
        var appointmentIds = new HashSet<int>();
        var parsedPayloads = new Dictionary<Guid, object>();

        foreach (var message in messages)
        {
            try
            {
                switch (message.Type)
                {
                    case OutboxMessageTypes.AppointmentCreated:
                    {
                        var p = Deserialize<AppointmentCreatedOutbox>(message.Payload);
                        parsedPayloads[message.Id] = p;
                        doctorIds.Add(p.DoctorId);
                        if (p.AppointmentId > 0) appointmentIds.Add(p.AppointmentId);
                        break;
                    }
                    case OutboxMessageTypes.AppointmentConfirmed:
                    {
                        var p = Deserialize<AppointmentConfirmedOutbox>(message.Payload);
                        parsedPayloads[message.Id] = p;
                        if (p.AppointmentId > 0)
                        {
                            confirmedApptIds.Add(p.AppointmentId);
                            appointmentIds.Add(p.AppointmentId);
                        }
                        break;
                    }
                    case OutboxMessageTypes.AppointmentRescheduled:
                    {
                        var p = Deserialize<AppointmentRescheduledOutbox>(message.Payload);
                        parsedPayloads[message.Id] = p;
                        doctorIds.Add(p.DoctorId);
                        if (p.AppointmentId > 0) appointmentIds.Add(p.AppointmentId);
                        break;
                    }
                    case OutboxMessageTypes.AppointmentCancelled:
                    {
                        var p = Deserialize<AppointmentCancelledOutbox>(message.Payload);
                        parsedPayloads[message.Id] = p;
                        doctorIds.Add(p.DoctorId);
                        patientIds.Add(p.PatientId);
                        if (p.AppointmentId > 0) appointmentIds.Add(p.AppointmentId);
                        break;
                    }
                    case OutboxMessageTypes.AppointmentReminder:
                    {
                        var p = Deserialize<AppointmentReminderOutbox>(message.Payload);
                        parsedPayloads[message.Id] = p;
                        patientIds.Add(p.PatientId);
                        if (p.AppointmentId > 0) appointmentIds.Add(p.AppointmentId);
                        break;
                    }
                    case OutboxMessageTypes.SendDoctorSms:
                        parsedPayloads[message.Id] = Deserialize<SendDoctorSmsOutbox>(message.Payload);
                        break;
                    case OutboxMessageTypes.EmailVerification:
                        parsedPayloads[message.Id] = Deserialize<EmailVerificationOutbox>(message.Payload);
                        break;
                    case OutboxMessageTypes.PasswordReset:
                        parsedPayloads[message.Id] = Deserialize<PasswordResetOutbox>(message.Payload);
                        break;
                }
            }
            catch
            {
                // Invalid JSON will be caught and recorded in DispatchAsync per message.
            }
        }

        var confirmedAppointments = confirmedApptIds.Count > 0
            ? await _db.Appointments
                .AsNoTracking()
                .Where(a => confirmedApptIds.Contains(a.Id))
                .Select(a => new { a.Id, a.PatientId, PatientUserId = a.Patient.ApplicationUserId })
                .ToDictionaryAsync(a => a.Id, a => (a.PatientId, a.PatientUserId), cancellationToken)
            : new Dictionary<int, (int PatientId, string PatientUserId)>();

        foreach (var entry in confirmedAppointments.Values)
            patientIds.Add(entry.PatientId);

        var doctors = doctorIds.Count > 0
            ? await _db.Doctors
                .AsNoTracking()
                .Where(d => doctorIds.Contains(d.Id))
                .Select(d => new DoctorInfo(d.Id, d.ApplicationUserId, d.PhoneNumber))
                .ToDictionaryAsync(d => d.Id, cancellationToken)
            : new Dictionary<int, DoctorInfo>();

        var patients = patientIds.Count > 0
            ? await _db.Patients
                .AsNoTracking()
                .Where(p => patientIds.Contains(p.Id))
                .Select(p => new { p.Id, p.ApplicationUserId })
                .ToDictionaryAsync(p => p.Id, p => p.ApplicationUserId, cancellationToken)
            : new Dictionary<int, string>();

        var existingKeys = appointmentIds.Count > 0
            ? (await _db.Notifications
                .AsNoTracking()
                .Where(n => n.AppointmentId != null && appointmentIds.Contains(n.AppointmentId.Value))
                .Select(n => new NotificationKey(n.DoctorId, n.PatientId, n.AppointmentId, n.Type))
                .ToListAsync(cancellationToken))
                .ToHashSet()
            : new HashSet<NotificationKey>();

        return new BatchContext(parsedPayloads, doctors, patients, confirmedAppointments, existingKeys);
    }

    private async Task DispatchAsync(
        OutboxMessage message,
        BatchContext ctx,
        List<(Notification Notification, string? TargetUserId)> pendingNotifications,
        List<OutboxMessage> pendingOutboxMessages,
        CancellationToken cancellationToken)
    {
        switch (message.Type)
        {
            case OutboxMessageTypes.AppointmentCreated:
            {
                var payload = ctx.GetPayload<AppointmentCreatedOutbox>(message);
                if (ctx.Doctors.TryGetValue(payload.DoctorId, out var doctor))
                {
                    int? apptId = payload.AppointmentId == 0 ? null : payload.AppointmentId;
                    StageNotification(
                        ctx, pendingNotifications,
                        doctorId: doctor.Id, patientId: null, targetUserId: doctor.UserId,
                        appointmentId: apptId, type: "NewBooking",
                        text: $"New appointment: {payload.PatientName} on {payload.AppointmentDateTime:g}");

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

                            pendingOutboxMessages.Add(new OutboxMessage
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
                var payload = ctx.GetPayload<SendDoctorSmsOutbox>(message);
                await _sms.SendAsync(payload.PhoneNumber, payload.Message);
                break;
            }
            case OutboxMessageTypes.AppointmentConfirmed:
            {
                var payload = ctx.GetPayload<AppointmentConfirmedOutbox>(message);
                if (ctx.ConfirmedAppointments.TryGetValue(payload.AppointmentId, out var apptInfo))
                {
                    StageNotification(
                        ctx, pendingNotifications,
                        doctorId: null, patientId: apptInfo.PatientId, targetUserId: apptInfo.PatientUserId,
                        appointmentId: payload.AppointmentId, type: "BookingConfirmed",
                        text: $"Your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:g} is confirmed.");
                }

                if (!string.IsNullOrWhiteSpace(payload.PatientEmail))
                {
                    await _email.SendAsync(payload.PatientEmail, "Appointment Confirmed",
                        $"Dear {payload.PatientName}, your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f} has been confirmed.");
                }
                break;
            }
            case OutboxMessageTypes.AppointmentRescheduled:
            {
                var payload = ctx.GetPayload<AppointmentRescheduledOutbox>(message);
                ctx.Doctors.TryGetValue(payload.DoctorId, out var doctor);

                StageNotification(
                    ctx, pendingNotifications,
                    doctorId: payload.DoctorId, patientId: null, targetUserId: doctor?.UserId,
                    appointmentId: payload.AppointmentId, type: "BookingRescheduled",
                    text: $"Appointment rescheduled by {payload.PatientName} from {payload.OldDateTime:g} to {payload.NewDateTime:g} (pending reconfirmation).");
                break;
            }
            case OutboxMessageTypes.AppointmentCancelled:
            {
                var payload = ctx.GetPayload<AppointmentCancelledOutbox>(message);
                ctx.Doctors.TryGetValue(payload.DoctorId, out var doctor);
                ctx.Patients.TryGetValue(payload.PatientId, out var patientUserId);

                StageNotification(
                    ctx, pendingNotifications,
                    doctorId: payload.DoctorId, patientId: null, targetUserId: doctor?.UserId,
                    appointmentId: payload.AppointmentId, type: "BookingCancelled",
                    text: $"Appointment on {payload.AppointmentDateTime:g} ({payload.PatientName}) was cancelled: {payload.Reason}.");

                StageNotification(
                    ctx, pendingNotifications,
                    doctorId: null, patientId: payload.PatientId, targetUserId: patientUserId,
                    appointmentId: payload.AppointmentId, type: "BookingCancelled",
                    text: $"Your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:g} was cancelled.");

                if (!string.IsNullOrWhiteSpace(payload.PatientEmail))
                {
                    await _email.SendAsync(payload.PatientEmail, "Appointment Cancelled",
                        $"Dear {payload.PatientName}, your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f} has been cancelled ({payload.Reason}).");
                }
                break;
            }
            case OutboxMessageTypes.AppointmentReminder:
            {
                var payload = ctx.GetPayload<AppointmentReminderOutbox>(message);
                ctx.Patients.TryGetValue(payload.PatientId, out var patientUserId);

                StageNotification(
                    ctx, pendingNotifications,
                    doctorId: null, patientId: payload.PatientId, targetUserId: patientUserId,
                    appointmentId: payload.AppointmentId, type: "Reminder",
                    text: $"Reminder: you have an appointment with {payload.DoctorName} on {payload.AppointmentDateTime:g}.");

                if (!string.IsNullOrWhiteSpace(payload.PatientEmail))
                {
                    await _email.SendAsync(payload.PatientEmail, "Appointment Reminder",
                        $"Dear {payload.PatientName}, this is a reminder for your appointment with {payload.DoctorName} on {payload.AppointmentDateTime:f}.");
                }
                break;
            }
            case OutboxMessageTypes.EmailVerification:
            {
                var payload = ctx.GetPayload<EmailVerificationOutbox>(message);
                await _email.SendAsync(payload.Email, "Confirm your email",
                    $"Hello {payload.FullName}, use the following confirmation token for userId={payload.UserId}: {payload.Token}");
                break;
            }
            case OutboxMessageTypes.PasswordReset:
            {
                var payload = ctx.GetPayload<PasswordResetOutbox>(message);
                await _email.SendAsync(payload.Email, "Reset your password",
                    $"Use the following password reset token: {payload.Token}");
                break;
            }
            default:
                _logger.LogWarning("Unknown outbox message type {Type}", message.Type);
                break;
        }
    }

    private static void StageNotification(
        BatchContext ctx,
        List<(Notification Notification, string? TargetUserId)> pending,
        int? doctorId,
        int? patientId,
        string? targetUserId,
        int? appointmentId,
        string type,
        string text)
    {
        var key = new NotificationKey(doctorId, patientId, appointmentId, type);
        if (appointmentId is not null && !ctx.ExistingNotifications.Add(key))
            return;

        pending.Add((new Notification
        {
            DoctorId = doctorId,
            PatientId = patientId,
            AppointmentId = appointmentId,
            Type = type,
            Message = text
        }, targetUserId));
    }

    private static T Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json)
           ?? throw new InvalidOperationException($"Invalid {typeof(T).Name} outbox payload.");

    private sealed record DoctorInfo(int Id, string UserId, string? PhoneNumber);

    private readonly record struct NotificationKey(int? DoctorId, int? PatientId, int? AppointmentId, string Type);

    private sealed record BatchContext(
        Dictionary<Guid, object> Payloads,
        Dictionary<int, DoctorInfo> Doctors,
        Dictionary<int, string> Patients,
        Dictionary<int, (int PatientId, string PatientUserId)> ConfirmedAppointments,
        HashSet<NotificationKey> ExistingNotifications)
    {
        public T GetPayload<T>(OutboxMessage message)
        {
            if (Payloads.TryGetValue(message.Id, out var cached) && cached is T typed)
                return typed;
            return Deserialize<T>(message.Payload);
        }
    }
}
