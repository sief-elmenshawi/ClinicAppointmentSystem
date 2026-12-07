using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Queries.GetAppointmentById;

public class GetAppointmentByIdQueryHandler
    : IRequestHandler<GetAppointmentByIdQuery, Result<AppointmentDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    public GetAppointmentByIdQueryHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<Result<AppointmentDto>> Handle(
        GetAppointmentByIdQuery request, CancellationToken cancellationToken)
    {
        var row = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.Id == request.Id)
            .Select(a => new
            {
                Dto = new AppointmentDto(
                    a.Id,
                    a.Doctor.FullName,
                    a.Patient.FullName,
                    a.AppointmentDateTime,
                    a.Status,
                    a.Notes),
                DoctorUserId = a.Doctor.ApplicationUserId,
                PatientUserId = a.Patient.ApplicationUserId
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Result<AppointmentDto>.Failure(AppMessages.AppointmentNotFound, ErrorType.NotFound);

        var currentUserId = _currentUserService.UserId;
        var isAdmin = _currentUserService.IsInRole("Admin");
        var isParticipant = row.DoctorUserId == currentUserId || row.PatientUserId == currentUserId;

        if (!isAdmin && !isParticipant)
            return Result<AppointmentDto>.Failure(AppMessages.NotAuthorizedToViewAppointments, ErrorType.Forbidden);

        return Result<AppointmentDto>.Success(row.Dto);
    }
}
