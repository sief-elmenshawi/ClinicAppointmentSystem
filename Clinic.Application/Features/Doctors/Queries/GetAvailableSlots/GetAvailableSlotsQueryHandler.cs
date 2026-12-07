using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetAvailableSlots;

public class GetAvailableSlotsQueryHandler
    : IRequestHandler<GetAvailableSlotsQuery, Result<List<AvailableSlotDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;
    private readonly IClinicClock _clock;

    public GetAvailableSlotsQueryHandler(
        IApplicationDbContext context,
        ICacheService cache,
        IClinicClock clock)
    {
        _context = context;
        _cache = cache;
        _clock = clock;
    }

    public async Task<Result<List<AvailableSlotDto>>> Handle(
        GetAvailableSlotsQuery request, CancellationToken cancellationToken)
    {
        var doctorExists = await _context.Doctors
            .AsNoTracking()
            .AnyAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (!doctorExists)
            return Result<List<AvailableSlotDto>>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var cacheKey = CacheKeys.AvailableSlots(request.DoctorId, request.Date);
        var cached = await _cache.GetAsync<List<AvailableSlotDto>>(cacheKey, cancellationToken);
        if (cached is not null)
            return Result<List<AvailableSlotDto>>.Success(cached);

        var isUnavailable = await _context.DoctorUnavailabilities
            .AsNoTracking()
            .AnyAsync(u => u.DoctorId == request.DoctorId && u.Date == request.Date, cancellationToken);

        if (isUnavailable)
        {
            var empty = new List<AvailableSlotDto>();
            await _cache.SetAsync(cacheKey, empty, TimeSpan.FromSeconds(60), cancellationToken);
            return Result<List<AvailableSlotDto>>.Success(empty);
        }

        var dayOfWeek = request.Date.DayOfWeek;

        var workingHours = await _context.DoctorWorkingHours
            .AsNoTracking()
            .Where(w => w.DoctorId == request.DoctorId && w.DayOfWeek == dayOfWeek)
            .ToListAsync(cancellationToken);

        if (workingHours.Count == 0)
        {
            var empty = new List<AvailableSlotDto>();
            await _cache.SetAsync(cacheKey, empty, TimeSpan.FromSeconds(60), cancellationToken);
            return Result<List<AvailableSlotDto>>.Success(empty);
        }

        var dayStart = request.Date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);

        var bookedSlots = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == request.DoctorId
                        && a.AppointmentDateTime >= dayStart
                        && a.AppointmentDateTime < dayEnd
                        && a.Status != AppointmentStatus.Cancelled)
            .Select(a => a.AppointmentDateTime)
            .ToListAsync(cancellationToken);

        var bookedSet = bookedSlots.ToHashSet();

        var availableSlots = new List<AvailableSlotDto>();
        var now = _clock.Now;

        foreach (var wh in workingHours)
        {
            var slotStart = request.Date.ToDateTime(TimeOnly.FromTimeSpan(wh.StartTime));
            var shiftEnd = request.Date.ToDateTime(TimeOnly.FromTimeSpan(wh.EndTime));

            while (slotStart.AddMinutes(wh.SlotDurationMinutes) <= shiftEnd)
            {
                if (slotStart > now && !bookedSet.Contains(slotStart))
                {
                    var slotEnd = slotStart.AddMinutes(wh.SlotDurationMinutes);
                    availableSlots.Add(new AvailableSlotDto(slotStart, slotEnd));
                }

                slotStart = slotStart.AddMinutes(wh.SlotDurationMinutes);
            }
        }

        await _cache.SetAsync(cacheKey, availableSlots, TimeSpan.FromSeconds(45), cancellationToken);
        return Result<List<AvailableSlotDto>>.Success(availableSlots);
    }
}
