using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using static Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions;
using MediatR;

namespace Clinic.Application.Features.Doctors.Commands.AddWorkingHour;

public class AddWorkingHourCommandHandler : IRequestHandler<AddWorkingHourCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public AddWorkingHourCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<int>> Handle(AddWorkingHourCommand request, CancellationToken cancellationToken)
    {
        var doctorExists = await _context.Doctors
            .AnyAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (!doctorExists)
            return Result<int>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var overlaps = await _context.DoctorWorkingHours
            .Where(w => w.DoctorId == request.DoctorId && w.DayOfWeek == request.DayOfWeek)
            .AnyAsync(w => request.StartTime < w.EndTime && request.EndTime > w.StartTime,
                cancellationToken);

        if (overlaps)
            return Result<int>.Failure(AppMessages.WorkingHourOverlap, ErrorType.Conflict);

        var workingHour = new DoctorWorkingHour
        {
            DoctorId = request.DoctorId,
            DayOfWeek = request.DayOfWeek,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            SlotDurationMinutes = request.SlotDurationMinutes
        };

        _context.DoctorWorkingHours.Add(workingHour);
        await _context.SaveChangesAsync(cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.AvailableSlotsPrefix + request.DoctorId + ":", cancellationToken);

        return Result<int>.Success(workingHour.Id);
    }
}
