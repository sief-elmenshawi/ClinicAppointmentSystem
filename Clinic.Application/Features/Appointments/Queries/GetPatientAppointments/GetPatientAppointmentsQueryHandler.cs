using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Queries.GetPatientAppointments;

public class GetPatientAppointmentsQueryHandler
    : IRequestHandler<GetPatientAppointmentsQuery, Result<PagedResult<AppointmentDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    public GetPatientAppointmentsQueryHandler(
        IApplicationDbContext context, ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<Result<PagedResult<AppointmentDto>>> Handle(
        GetPatientAppointmentsQuery request, CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsInRole("Admin"))
        {
            var isOwner = await _context.Patients
                .AnyAsync(p => p.Id == request.PatientId
                               && p.ApplicationUserId == _currentUserService.UserId,
                    cancellationToken);

            if (!isOwner)
                return Result<PagedResult<AppointmentDto>>.Failure(
                    AppMessages.NotAuthorizedToViewAppointments, ErrorType.Forbidden);
        }

        var page = request.PageNumber <= 0 ? 1 : request.PageNumber;
        var size = request.PageSize <= 0 ? 20 : Math.Min(request.PageSize, 100);

        var query = _context.Appointments
            .AsNoTracking()
            .Where(a => a.PatientId == request.PatientId);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(a => a.AppointmentDateTime)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(a => new AppointmentDto(
                a.Id,
                a.Doctor.FullName,
                a.Patient.FullName,
                a.AppointmentDateTime,
                a.Status,
                a.Notes))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<AppointmentDto>>.Success(new PagedResult<AppointmentDto>
        {
            Items = items,
            PageNumber = page,
            PageSize = size,
            TotalCount = totalCount
        });
    }
}
