using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clinic.Infrastructure.Services;

public class AppointmentCleanupService : IAppointmentCleanupService
{
    private readonly ApplicationDbContext _context;
    private readonly IClinicClock _clock;
    private readonly ICacheService _cache;
    private readonly ILogger<AppointmentCleanupService> _logger;

    public AppointmentCleanupService(
        ApplicationDbContext context,
        IClinicClock clock,
        ICacheService cache,
        ILogger<AppointmentCleanupService> logger)
    {
        _context = context;
        _clock = clock;
        _cache = cache;
        _logger = logger;
    }

    public async Task CancelStalePendingAppointmentsAsync()
    {
        var now = _clock.Now;

        var affectedSlots = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Pending && a.AppointmentDateTime <= now)
            .Select(a => new { a.DoctorId, a.AppointmentDateTime })
            .ToListAsync();

        if (affectedSlots.Count == 0)
            return;

        int cancelled;
        if (_context.Database.IsRelational())
        {
            cancelled = await _context.Appointments
                .IgnoreQueryFilters()
                .Where(a => a.Status == AppointmentStatus.Pending && a.AppointmentDateTime <= now)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, AppointmentStatus.Cancelled));
        }
        else
        {
            var stale = await _context.Appointments
                .Where(a => a.Status == AppointmentStatus.Pending && a.AppointmentDateTime <= now)
                .ToListAsync();
            foreach (var appt in stale)
                appt.Status = AppointmentStatus.Cancelled;
            cancelled = stale.Count;
            if (cancelled > 0)
                await _context.SaveChangesAsync();
        }

        if (cancelled > 0)
        {
            foreach (var key in affectedSlots
                .Select(x => CacheKeys.AvailableSlots(x.DoctorId, DateOnly.FromDateTime(x.AppointmentDateTime)))
                .Distinct())
            {
                await _cache.RemoveAsync(key);
            }

            _logger.LogInformation("Cancelled {Count} stale pending appointments", cancelled);
        }
    }
}
