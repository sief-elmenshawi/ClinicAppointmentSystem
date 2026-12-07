using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clinic.Infrastructure.Services;

public class AppointmentReminderService : IAppointmentReminderService
{
    private readonly ApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly IClinicClock _clock;
    private readonly ILogger<AppointmentReminderService> _logger;

    public AppointmentReminderService(
        ApplicationDbContext context,
        IIdentityService identityService,
        IClinicClock clock,
        ILogger<AppointmentReminderService> logger)
    {
        _context = context;
        _identityService = identityService;
        _clock = clock;
        _logger = logger;
    }

    public async Task SendUpcomingAppointmentRemindersAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.Now;
        var windowEnd = now.AddHours(24);
        var utcNow = _clock.UtcNow;

        var dueAppointments = await _context.Appointments
            .Include(a => a.Doctor)
            .Include(a => a.Patient)
            .Where(a => a.Status == AppointmentStatus.Confirmed
                        && a.ReminderSentAtUtc == null
                        && a.AppointmentDateTime > now
                        && a.AppointmentDateTime <= windowEnd)
            .Take(100)
            .ToListAsync(cancellationToken);

        if (dueAppointments.Count == 0)
            return;

        foreach (var appt in dueAppointments)
        {
            var email = await _identityService.GetUserEmailAsync(appt.Patient.ApplicationUserId);
            appt.ReminderSentAtUtc = utcNow;

            _context.OutboxMessages.Add(new OutboxMessage
            {
                Type = OutboxMessageTypes.AppointmentReminder,
                Payload = JsonSerializer.Serialize(new AppointmentReminderOutbox(
                    appt.Id,
                    appt.DoctorId,
                    appt.PatientId,
                    appt.Doctor.FullName,
                    appt.Patient.FullName,
                    email,
                    appt.AppointmentDateTime))
            });
        }

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Queued reminders for {Count} upcoming appointments", dueAppointments.Count);
    }
}
