using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Admin.Queries.GetAuditLogs;

public record AuditLogDto(
    int Id,
    string UserId,
    string RequestName,
    string? RequestData,
    bool IsSuccessful,
    DateTime CreatedAt);

public record GetAuditLogsQuery(
    string? UserId = null,
    string? RequestName = null,
    bool? IsSuccessful = null,
    int PageNumber = 1,
    int PageSize = 20) : IRequest<Result<PagedResult<AuditLogDto>>>;

public class GetAuditLogsQueryHandler : IRequestHandler<GetAuditLogsQuery, Result<PagedResult<AuditLogDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetAuditLogsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<PagedResult<AuditLogDto>>> Handle(
        GetAuditLogsQuery request, CancellationToken cancellationToken)
    {
        var page = request.PageNumber <= 0 ? 1 : request.PageNumber;
        var size = request.PageSize <= 0 ? 20 : Math.Min(request.PageSize, 100);

        var query = _context.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.UserId))
            query = query.Where(l => l.UserId == request.UserId.Trim());

        if (!string.IsNullOrWhiteSpace(request.RequestName))
            query = query.Where(l => l.RequestName.Contains(request.RequestName.Trim()));

        if (request.IsSuccessful.HasValue)
            query = query.Where(l => l.IsSuccessful == request.IsSuccessful.Value);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(l => new AuditLogDto(
                l.Id, l.UserId, l.RequestName, l.RequestData, l.IsSuccessful, l.CreatedAt))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<AuditLogDto>>.Success(new PagedResult<AuditLogDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        });
    }
}
