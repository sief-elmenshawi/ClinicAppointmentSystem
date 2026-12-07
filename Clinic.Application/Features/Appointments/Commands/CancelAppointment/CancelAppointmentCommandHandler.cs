using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Commands.CancelAppointment;

public class CancelAppointmentCommandHandler : IRequestHandler<CancelAppointmentCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICacheService _cache;

    public CancelAppointmentCommandHandler(
        IApplicationDbContext context, ICurrentUserService currentUserService, ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(CancelAppointmentCommand request, CancellationToken cancellationToken)
    {
        var appointment = await _context.Appointments
            .Include(a => a.Doctor)
            .Include(a => a.Patient)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, cancellationToken);

        if (appointment is null)
            return Result<bool>.Failure(AppMessages.AppointmentNotFound, ErrorType.NotFound);

        var currentUserId = _currentUserService.UserId;
        var isAdmin = _currentUserService.IsInRole("Admin");
        var isOwner = appointment.Doctor.ApplicationUserId == currentUserId
                      || appointment.Patient.ApplicationUserId == currentUserId;

        if (!isAdmin && !isOwner)
            return Result<bool>.Failure(AppMessages.NotAuthorizedToCancelAppointment, ErrorType.Forbidden);

        if (appointment.Status == AppointmentStatus.Completed)
            return Result<bool>.Failure(AppMessages.CannotCancelCompletedAppointment, ErrorType.Conflict);

        if (appointment.Status == AppointmentStatus.Cancelled)
            return Result<bool>.Failure(AppMessages.AppointmentAlreadyCancelled, ErrorType.Conflict);

        if (appointment.Status == AppointmentStatus.NoShow)
            return Result<bool>.Failure(AppMessages.CannotCancelNoShowAppointment, ErrorType.Conflict);

        appointment.Status = AppointmentStatus.Cancelled;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<bool>.Failure(AppMessages.AppointmentModifiedConflict, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.AvailableSlots(appointment.DoctorId, DateOnly.FromDateTime(appointment.AppointmentDateTime)), cancellationToken);
        return Result<bool>.Success(true);
    }
}
