using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetDeletedDoctors;

public record DeletedDoctorDto(
    int Id,
    string FullName,
    string SpecializationName,
    decimal ConsultationFee,
    DateTime? DeletedAt);

public record GetDeletedDoctorsQuery(int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PagedResult<DeletedDoctorDto>>>;

public class GetDeletedDoctorsQueryHandler
    : IRequestHandler<GetDeletedDoctorsQuery, Result<PagedResult<DeletedDoctorDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetDeletedDoctorsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<PagedResult<DeletedDoctorDto>>> Handle(
        GetDeletedDoctorsQuery request, CancellationToken cancellationToken)
    {
        var (page, size) = PaginationHelper.Normalize(request.PageNumber, request.PageSize);

        var query = _context.Doctors
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(d => d.IsDeleted);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(d => d.DeletedAt)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(d => new DeletedDoctorDto(
                d.Id, d.FullName, d.Specialization.Name, d.ConsultationFee, d.DeletedAt))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<DeletedDoctorDto>>.Success(new PagedResult<DeletedDoctorDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        });
    }
}
