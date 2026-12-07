using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Commands.CompleteAppointment;

public class CompleteAppointmentCommandHandler : IRequestHandler<CompleteAppointmentCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    public CompleteAppointmentCommandHandler(
        IApplicationDbContext context, ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<Result<bool>> Handle(CompleteAppointmentCommand request, CancellationToken cancellationToken)
    {
        var appointment = await _context.Appointments
            .Include(a => a.Doctor)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, cancellationToken);

        if (appointment is null)
            return Result<bool>.Failure(AppMessages.AppointmentNotFound, ErrorType.NotFound);

        if (appointment.Doctor.ApplicationUserId != _currentUserService.UserId)
            return Result<bool>.Failure(AppMessages.NotAuthorizedToCompleteAppointment, ErrorType.Forbidden);

        if (appointment.Status == AppointmentStatus.Cancelled)
            return Result<bool>.Failure(AppMessages.CannotCompleteCancelledAppointment, ErrorType.Conflict);

        if (appointment.Status == AppointmentStatus.Completed)
            return Result<bool>.Failure(AppMessages.AppointmentAlreadyCompleted, ErrorType.Conflict);

        if (appointment.Status == AppointmentStatus.NoShow)
            return Result<bool>.Failure(AppMessages.CannotCompleteNoShowAppointment, ErrorType.Conflict);

        if (appointment.Status != AppointmentStatus.Confirmed)
            return Result<bool>.Failure(AppMessages.OnlyConfirmedCanBeCompleted, ErrorType.Conflict);

        appointment.Status = AppointmentStatus.Completed;
        appointment.Notes = request.Notes;

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<bool>.Failure(AppMessages.AppointmentModifiedConflict, ErrorType.Conflict);
        }

        return Result<bool>.Success(true);
    }
}
