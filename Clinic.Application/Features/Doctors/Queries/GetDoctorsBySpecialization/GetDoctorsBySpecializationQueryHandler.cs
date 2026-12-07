using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetDoctorsBySpecialization;

public class GetDoctorsBySpecializationQueryHandler
    : IRequestHandler<GetDoctorsBySpecializationQuery, Result<PagedResult<DoctorDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public GetDoctorsBySpecializationQueryHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<PagedResult<DoctorDto>>> Handle(
        GetDoctorsBySpecializationQuery request, CancellationToken cancellationToken)
    {
        var page = request.PageNumber <= 0 ? 1 : request.PageNumber;
        var size = request.PageSize <= 0 ? 20 : Math.Min(request.PageSize, 100);
        var key = CacheKeys.DoctorsBySpecialization(request.SpecializationId, page, size);

        var cached = await _cache.GetAsync<PagedResult<DoctorDto>>(key, cancellationToken);
        if (cached is not null)
            return Result<PagedResult<DoctorDto>>.Success(cached);

        var query = _context.Doctors
            .AsNoTracking()
            .Where(d => d.SpecializationId == request.SpecializationId);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(d => d.FullName)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(d => new DoctorDto(d.Id, d.FullName, d.Specialization.Name, d.ConsultationFee))
            .ToListAsync(cancellationToken);

        var result = new PagedResult<DoctorDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        };

        await _cache.SetAsync(key, result, TimeSpan.FromMinutes(5), cancellationToken);
        return Result<PagedResult<DoctorDto>>.Success(result);
    }
}
