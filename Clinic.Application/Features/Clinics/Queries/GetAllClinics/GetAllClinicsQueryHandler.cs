using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Application.Features.Specializations.Queries.GetAllSpecializations;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Clinics.Queries.GetAllClinics;

public class GetAllClinicsQueryHandler : IRequestHandler<GetAllClinicsQuery, Result<List<ClinicDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public GetAllClinicsQueryHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<List<ClinicDto>>> Handle(
        GetAllClinicsQuery request, CancellationToken cancellationToken)
    {
        var cached = await _cache.GetAsync<List<ClinicDto>>(CacheKeys.ClinicsAll, cancellationToken);
        if (cached is not null)
            return Result<List<ClinicDto>>.Success(cached);

        var departments = await _context.Departments
            .AsNoTracking()
            .Include(d => d.Specializations)
            .OrderBy(d => d.Id)
            .ToListAsync(cancellationToken);

        var result = departments.Select(department => new ClinicDto(
            department.Id,
            department.Name,
            department.Specializations
                .OrderBy(s => s.Name)
                .Select(s => new SpecializationDto(s.Id, s.Name))
                .ToList()))
            .ToList();

        await _cache.SetAsync(CacheKeys.ClinicsAll, result, TimeSpan.FromMinutes(10), cancellationToken);
        return Result<List<ClinicDto>>.Success(result);
    }
}
