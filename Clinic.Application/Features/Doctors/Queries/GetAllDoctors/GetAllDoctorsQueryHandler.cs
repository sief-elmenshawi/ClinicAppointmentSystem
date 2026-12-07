using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Queries.GetAllDoctors;

public class GetAllDoctorsQueryHandler
    : IRequestHandler<GetAllDoctorsQuery, Result<PagedResult<DoctorListItemDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetAllDoctorsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<PagedResult<DoctorListItemDto>>> Handle(
        GetAllDoctorsQuery request, CancellationToken cancellationToken)
    {
        var page = request.PageNumber <= 0 ? 1 : request.PageNumber;
        var size = request.PageSize <= 0 ? 20 : Math.Min(request.PageSize, 100);

        var query = _context.Doctors.AsNoTracking()
            .Include(d => d.Specialization);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(d => d.FullName)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(d => new DoctorListItemDto(
                d.Id, d.FullName, d.Specialization.Name, d.ConsultationFee))
            .ToListAsync(cancellationToken);

        var result = new PagedResult<DoctorListItemDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        };

        return Result<PagedResult<DoctorListItemDto>>.Success(result);
    }
}
