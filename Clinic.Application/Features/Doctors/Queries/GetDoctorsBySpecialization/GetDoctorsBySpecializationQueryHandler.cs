using Clinic.Application.Common;
using Clinic.Application.Common.Specifications;
using Clinic.Application.Features.Doctors.Specifications;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetDoctorsBySpecialization;

public class GetDoctorsBySpecializationQueryHandler
    : IRequestHandler<GetDoctorsBySpecializationQuery, Result<List<DoctorDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public GetDoctorsBySpecializationQueryHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<List<DoctorDto>>> Handle(
        GetDoctorsBySpecializationQuery request, CancellationToken cancellationToken)
    {
        var key = CacheKeys.DoctorsBySpecialization(request.SpecializationId);
        var cached = await _cache.GetAsync<List<DoctorDto>>(key, cancellationToken);
        if (cached is not null)
            return Result<List<DoctorDto>>.Success(cached);

        var spec = new DoctorsBySpecializationSpec(request.SpecializationId);

        var doctors = await SpecificationEvaluator<Doctor>
            .GetQuery(_context.Doctors.AsNoTracking(), spec)
            .Select(d => new DoctorDto(d.Id, d.FullName, d.Specialization.Name, d.ConsultationFee))
            .ToListAsync(cancellationToken);

        await _cache.SetAsync(key, doctors, TimeSpan.FromMinutes(5), cancellationToken);
        return Result<List<DoctorDto>>.Success(doctors);
    }
}
