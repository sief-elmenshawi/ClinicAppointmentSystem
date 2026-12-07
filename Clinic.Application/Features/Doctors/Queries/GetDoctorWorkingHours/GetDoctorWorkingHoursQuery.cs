using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetDoctorWorkingHours;

public record DoctorWorkingHourDto(int Id, DayOfWeek DayOfWeek, TimeSpan StartTime, TimeSpan EndTime, int SlotDurationMinutes);

public record GetDoctorWorkingHoursQuery(int DoctorId) : IRequest<Result<List<DoctorWorkingHourDto>>>;

public class GetDoctorWorkingHoursQueryHandler
    : IRequestHandler<GetDoctorWorkingHoursQuery, Result<List<DoctorWorkingHourDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetDoctorWorkingHoursQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<List<DoctorWorkingHourDto>>> Handle(
        GetDoctorWorkingHoursQuery request, CancellationToken cancellationToken)
    {
        var doctorExists = await _context.Doctors
            .AsNoTracking()
            .AnyAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (!doctorExists)
            return Result<List<DoctorWorkingHourDto>>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var items = await _context.DoctorWorkingHours
            .AsNoTracking()
            .Where(w => w.DoctorId == request.DoctorId)
            .OrderBy(w => w.DayOfWeek)
            .ThenBy(w => w.StartTime)
            .Select(w => new DoctorWorkingHourDto(w.Id, w.DayOfWeek, w.StartTime, w.EndTime, w.SlotDurationMinutes))
            .ToListAsync(cancellationToken);

        return Result<List<DoctorWorkingHourDto>>.Success(items);
    }
}
