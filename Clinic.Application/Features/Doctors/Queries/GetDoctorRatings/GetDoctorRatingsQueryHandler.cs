using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetDoctorRatings;

public class GetDoctorRatingsQueryHandler
    : IRequestHandler<GetDoctorRatingsQuery, Result<DoctorRatingsSummaryDto>>
{
    private const int MaxRatingsListed = 50;

    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public GetDoctorRatingsQueryHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<DoctorRatingsSummaryDto>> Handle(
        GetDoctorRatingsQuery request, CancellationToken cancellationToken)
    {
        var doctorExists = await _context.Doctors
            .AsNoTracking()
            .AnyAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (!doctorExists)
            return Result<DoctorRatingsSummaryDto>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var key = CacheKeys.DoctorRatings(request.DoctorId);
        var cached = await _cache.GetAsync<DoctorRatingsSummaryDto>(key, cancellationToken);
        if (cached is not null)
            return Result<DoctorRatingsSummaryDto>.Success(cached);

        var stats = await _context.DoctorRatings
            .AsNoTracking()
            .Where(r => r.DoctorId == request.DoctorId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalCount = g.Count(),
                Average = g.Average(r => (double)r.Score)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var totalCount = stats?.TotalCount ?? 0;
        var average = stats?.Average ?? 0;

        var ratings = totalCount > 0
            ? await _context.DoctorRatings
                .AsNoTracking()
                .Where(r => r.DoctorId == request.DoctorId)
                .OrderByDescending(r => r.CreatedAt)
                .Take(MaxRatingsListed)
                .Select(r => new DoctorRatingDto(r.Patient.FullName, r.Score, r.Comment, r.CreatedAt))
                .ToListAsync(cancellationToken)
            : new List<DoctorRatingDto>();

        var summary = new DoctorRatingsSummaryDto(
            AverageScore: Math.Round(average, 2),
            TotalRatings: totalCount,
            Ratings: ratings);

        await _cache.SetAsync(key, summary, TimeSpan.FromMinutes(2), cancellationToken);
        return Result<DoctorRatingsSummaryDto>.Success(summary);
    }
}
