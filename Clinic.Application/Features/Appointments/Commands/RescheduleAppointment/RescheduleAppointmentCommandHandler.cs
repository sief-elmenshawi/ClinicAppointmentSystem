using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Commands.RescheduleAppointment;

public class RescheduleAppointmentCommandHandler
    : IRequestHandler<RescheduleAppointmentCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICacheService _cache;

    public RescheduleAppointmentCommandHandler(
        IApplicationDbContext context, ICurrentUserService currentUserService, ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(RescheduleAppointmentCommand request, CancellationToken cancellationToken)
    {
        var appointment = await _context.Appointments
            .Include(a => a.Patient)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, cancellationToken);

        if (appointment is null)
            return Result<bool>.Failure(AppMessages.AppointmentNotFound, ErrorType.NotFound);

        var isOwner = appointment.Patient.ApplicationUserId == _currentUserService.UserId;
        if (!isOwner)
            return Result<bool>.Failure(AppMessages.NotAuthorizedToRescheduleAppointment, ErrorType.Forbidden);

        if (appointment.Status is AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.NoShow)
            return Result<bool>.Failure(AppMessages.CannotRescheduleAppointment, ErrorType.Conflict);

        var slotCheck = await AppointmentSlotChecker.ValidateSlotAsync(
            _context, appointment.DoctorId, request.NewDateTime,
            excludeAppointmentId: appointment.Id, isReschedule: true, cancellationToken);
        if (!slotCheck.IsSuccess)
            return slotCheck;

        var oldDateTime = appointment.AppointmentDateTime;
        var oldDate = DateOnly.FromDateTime(oldDateTime);
        var newDate = DateOnly.FromDateTime(request.NewDateTime);
        var wasConfirmed = appointment.Status == AppointmentStatus.Confirmed;

        appointment.AppointmentDateTime = request.NewDateTime;
        appointment.Status = AppointmentStatus.Pending; // needs reconfirmation after reschedule

        if (wasConfirmed)
        {
            _context.OutboxMessages.Add(new OutboxMessage
            {
                Type = OutboxMessageTypes.AppointmentRescheduled,
                Payload = JsonSerializer.Serialize(new AppointmentRescheduledOutbox(
                    appointment.Id, appointment.DoctorId, appointment.Patient.FullName, oldDateTime, request.NewDateTime))
            });
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<bool>.Failure(AppMessages.AppointmentModifiedConflict, ErrorType.Conflict);
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            return Result<bool>.Failure(AppMessages.NewSlotJustBooked, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.AvailableSlots(appointment.DoctorId, oldDate), cancellationToken);
        await _cache.RemoveAsync(CacheKeys.AvailableSlots(appointment.DoctorId, newDate), cancellationToken);

        return Result<bool>.Success(true);
    }
}
