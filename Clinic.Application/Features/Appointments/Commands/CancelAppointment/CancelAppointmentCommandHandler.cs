using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Commands.CancelAppointment;

public class CancelAppointmentCommandHandler : IRequestHandler<CancelAppointmentCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly IIdentityService _identityService;
    private readonly ICacheService _cache;

    public CancelAppointmentCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        IIdentityService identityService,
        ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _identityService = identityService;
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

        var patientEmail = await _identityService.GetUserEmailAsync(appointment.Patient.ApplicationUserId);
        _context.OutboxMessages.Add(new OutboxMessage
        {
            Type = OutboxMessageTypes.AppointmentCancelled,
            Payload = JsonSerializer.Serialize(new AppointmentCancelledOutbox(
                appointment.Id,
                appointment.DoctorId,
                appointment.PatientId,
                appointment.Doctor.FullName,
                appointment.Patient.FullName,
                patientEmail,
                appointment.AppointmentDateTime,
                isAdmin ? "Cancelled by clinic admin" : "Cancelled"))
        });

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<bool>.Failure(AppMessages.AppointmentModifiedConflict, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.AvailableSlots(appointment.DoctorId, DateOnly.FromDateTime(appointment.AppointmentDateTime)), cancellationToken);
        ClinicMetrics.AppointmentsCancelled.Add(1);
        return Result<bool>.Success(true);
    }
}
