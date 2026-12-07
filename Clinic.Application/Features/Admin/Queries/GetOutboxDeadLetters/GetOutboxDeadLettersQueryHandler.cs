using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Admin.Queries.GetOutboxDeadLetters;

public class GetOutboxDeadLettersQueryHandler
    : IRequestHandler<GetOutboxDeadLettersQuery, Result<PagedResult<OutboxDeadLetterDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetOutboxDeadLettersQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<PagedResult<OutboxDeadLetterDto>>> Handle(
        GetOutboxDeadLettersQuery request, CancellationToken cancellationToken)
    {
        var (page, size) = PaginationHelper.Normalize(request.PageNumber, request.PageSize);

        var query = _context.OutboxMessages
            .AsNoTracking()
            .Where(m => m.ProcessedOnUtc == null && m.Attempts >= 10);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(m => m.OccurredOnUtc)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(m => new OutboxDeadLetterDto(m.Id, m.Type, m.Attempts, m.Error, m.OccurredOnUtc))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<OutboxDeadLetterDto>>.Success(new PagedResult<OutboxDeadLetterDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        });
    }
}
