using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Clinic.Application.Features.Appointments.Commands.ConfirmAppointment;

public class ConfirmAppointmentCommandHandler
    : IRequestHandler<ConfirmAppointmentCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly IIdentityService _identityService;
    private readonly ILogger<ConfirmAppointmentCommandHandler> _logger;
    private readonly ICacheService _cache;

    public ConfirmAppointmentCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        IIdentityService identityService,
        ILogger<ConfirmAppointmentCommandHandler> logger,
        ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _identityService = identityService;
        _logger = logger;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(
        ConfirmAppointmentCommand request, CancellationToken cancellationToken)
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
            return Result<bool>.Failure(AppMessages.CanOnlyConfirmOwnAppointments, ErrorType.Forbidden);

        if (appointment.Status != AppointmentStatus.Pending)
            return Result<bool>.Failure(AppMessages.OnlyPendingCanBeConfirmed, ErrorType.Conflict);

        appointment.Status = AppointmentStatus.Confirmed;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<bool>.Failure(AppMessages.AppointmentModifiedConflict, ErrorType.Conflict);
        }

        try
        {
            var patient = await _context.Patients
                .FirstOrDefaultAsync(p => p.Id == appointment.PatientId, cancellationToken);
            if (patient is not null)
            {
                var email = await _identityService.GetUserEmailAsync(patient.ApplicationUserId);
                if (!string.IsNullOrWhiteSpace(email))
                {
                    _context.OutboxMessages.Add(new Domain.Entities.OutboxMessage
                    {
                        Type = OutboxMessageTypes.AppointmentConfirmed,
                        Payload = JsonSerializer.Serialize(new AppointmentConfirmedOutbox(
                            appointment.Id, doctor.FullName, patient.FullName, email, appointment.AppointmentDateTime))
                    });
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Appointment {AppointmentId} confirmed but failed to enqueue outbox notification.", appointment.Id);
        }

        await _cache.RemoveAsync(CacheKeys.AvailableSlots(appointment.DoctorId, DateOnly.FromDateTime(appointment.AppointmentDateTime)), cancellationToken);
        return Result<bool>.Success(true);
    }
}
