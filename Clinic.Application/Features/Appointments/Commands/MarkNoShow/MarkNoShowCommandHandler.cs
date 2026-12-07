using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Commands.MarkNoShow;

public class MarkNoShowCommandHandler : IRequestHandler<MarkNoShowCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICacheService _cache;

    public MarkNoShowCommandHandler(
        IApplicationDbContext context, ICurrentUserService currentUserService, ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(
        MarkNoShowCommand request, CancellationToken cancellationToken)
    {
        var currentUserId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(currentUserId))
            return Result<bool>.Failure(AppMessages.Unauthorized, ErrorType.Forbidden);

        var doctor = await _context.Doctors
            .FirstOrDefaultAsync(d => d.ApplicationUserId == currentUserId, cancellationToken);

        if (doctor is null)
            return Result<bool>.Failure(AppMessages.DoctorProfileNotFound, ErrorType.NotFound);

        var appointment = await _context.Appointments
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, cancellationToken);

        if (appointment is null)
            return Result<bool>.Failure(AppMessages.AppointmentNotFound, ErrorType.NotFound);

        if (appointment.DoctorId != doctor.Id)
            return Result<bool>.Failure(AppMessages.CanOnlyUpdateOwnAppointments, ErrorType.Forbidden);

        if (appointment.Status is AppointmentStatus.Completed or AppointmentStatus.Cancelled
            or AppointmentStatus.NoShow)
            return Result<bool>.Failure(AppMessages.CannotMarkAsNoShow, ErrorType.Conflict);

        appointment.Status = AppointmentStatus.NoShow;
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
