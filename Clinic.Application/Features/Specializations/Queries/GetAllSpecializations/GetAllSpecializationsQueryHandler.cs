using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Specializations.Queries.GetAllSpecializations;

public class GetAllSpecializationsQueryHandler
    : IRequestHandler<GetAllSpecializationsQuery, Result<PagedResult<SpecializationDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public GetAllSpecializationsQueryHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<PagedResult<SpecializationDto>>> Handle(
        GetAllSpecializationsQuery request, CancellationToken cancellationToken)
    {
        var page = request.PageNumber <= 0 ? 1 : request.PageNumber;
        var size = request.PageSize <= 0 ? 10 : Math.Min(request.PageSize, 100);
        var key = CacheKeys.Specializations(page, size);

        var cached = await _cache.GetAsync<PagedResult<SpecializationDto>>(key, cancellationToken);
        if (cached is not null)
            return Result<PagedResult<SpecializationDto>>.Success(cached);

        var query = _context.Specializations.AsNoTracking();
        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(s => s.Name)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(s => new SpecializationDto(s.Id, s.Name))
            .ToListAsync(cancellationToken);

        var result = new PagedResult<SpecializationDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        };

        await _cache.SetAsync(key, result, TimeSpan.FromMinutes(10), cancellationToken);
        return Result<PagedResult<SpecializationDto>>.Success(result);
    }
}
