using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetDoctorUnavailabilities;

public record DoctorUnavailabilityDto(int Id, DateOnly Date, string? Reason);

public record GetDoctorUnavailabilitiesQuery(int DoctorId) : IRequest<Result<List<DoctorUnavailabilityDto>>>;

public class GetDoctorUnavailabilitiesQueryHandler
    : IRequestHandler<GetDoctorUnavailabilitiesQuery, Result<List<DoctorUnavailabilityDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetDoctorUnavailabilitiesQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<List<DoctorUnavailabilityDto>>> Handle(
        GetDoctorUnavailabilitiesQuery request, CancellationToken cancellationToken)
    {
        var doctorExists = await _context.Doctors
            .AsNoTracking()
            .AnyAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (!doctorExists)
            return Result<List<DoctorUnavailabilityDto>>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var items = await _context.DoctorUnavailabilities
            .AsNoTracking()
            .Where(u => u.DoctorId == request.DoctorId)
            .OrderBy(u => u.Date)
            .Select(u => new DoctorUnavailabilityDto(u.Id, u.Date, u.Reason))
            .ToListAsync(cancellationToken);

        return Result<List<DoctorUnavailabilityDto>>.Success(items);
    }
}
