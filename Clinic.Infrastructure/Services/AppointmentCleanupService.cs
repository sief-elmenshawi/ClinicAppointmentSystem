using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clinic.Infrastructure.Services;

public class AppointmentCleanupService : IAppointmentCleanupService
{
    private readonly ApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly IClinicClock _clock;
    private readonly ICacheService _cache;
    private readonly ILogger<AppointmentCleanupService> _logger;

    public AppointmentCleanupService(
        ApplicationDbContext context,
        IIdentityService identityService,
        IClinicClock clock,
        ICacheService cache,
        ILogger<AppointmentCleanupService> logger)
    {
        _context = context;
        _identityService = identityService;
        _clock = clock;
        _cache = cache;
        _logger = logger;
    }

    public async Task CancelStalePendingAppointmentsAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.Now;

        var staleSlots = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Pending && a.AppointmentDateTime <= now)
            .Select(a => new
            {
                a.Id,
                a.DoctorId,
                a.PatientId,
                DoctorName = a.Doctor.FullName,
                PatientName = a.Patient.FullName,
                PatientUserId = a.Patient.ApplicationUserId,
                a.AppointmentDateTime
            })
            .ToListAsync(cancellationToken);

        if (staleSlots.Count == 0)
            return;

        int cancelled;
        if (_context.Database.IsRelational())
        {
            cancelled = await _context.Appointments
                .IgnoreQueryFilters()
                .Where(a => a.Status == AppointmentStatus.Pending && a.AppointmentDateTime <= now)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(a => a.Status, AppointmentStatus.Cancelled),
                    cancellationToken);
        }
        else
        {
            var stale = await _context.Appointments
                .Where(a => a.Status == AppointmentStatus.Pending && a.AppointmentDateTime <= now)
                .ToListAsync(cancellationToken);
            foreach (var appt in stale)
                appt.Status = AppointmentStatus.Cancelled;
            cancelled = stale.Count;
            if (cancelled > 0)
                await _context.SaveChangesAsync(cancellationToken);
        }

        if (cancelled > 0)
        {
            var emailsByUserId = await _identityService.GetUserEmailsByIdsAsync(
                staleSlots.Select(s => s.PatientUserId), cancellationToken);

            foreach (var item in staleSlots)
            {
                emailsByUserId.TryGetValue(item.PatientUserId, out var email);

                _context.OutboxMessages.Add(new OutboxMessage
                {
                    Type = OutboxMessageTypes.AppointmentCancelled,
                    Payload = JsonSerializer.Serialize(new AppointmentCancelledOutbox(
                        item.Id,
                        item.DoctorId,
                        item.PatientId,
                        item.DoctorName,
                        item.PatientName,
                        email,
                        item.AppointmentDateTime,
                        "Expired unconfirmed appointment"))
                });
            }
            await _context.SaveChangesAsync(cancellationToken);

            var cacheKeys = staleSlots
                .Select(x => CacheKeys.AvailableSlots(x.DoctorId, DateOnly.FromDateTime(x.AppointmentDateTime)))
                .Distinct();
            await Task.WhenAll(cacheKeys.Select(key => _cache.RemoveAsync(key, cancellationToken)));

            _logger.LogInformation("Cancelled {Count} stale pending appointments", cancelled);
        }
    }
}
