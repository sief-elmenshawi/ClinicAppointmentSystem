using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.DeleteDoctor;

public class DeleteDoctorCommandHandler : IRequestHandler<DeleteDoctorCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly IClinicClock _clock;
    private readonly ICacheService _cache;

    public DeleteDoctorCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        IClinicClock clock,
        ICacheService cache)
    {
        _context = context;
        _identityService = identityService;
        _clock = clock;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(DeleteDoctorCommand request, CancellationToken cancellationToken)
    {
        var doctor = await _context.Doctors
            .FirstOrDefaultAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (doctor is null)
            return Result<bool>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        // Soft Delete
        doctor.IsDeleted = true;
        doctor.DeletedAt = _clock.UtcNow;

        // Cancel upcoming Pending/Confirmed appointments for this doctor and notify patients.
        var upcomingAppointments = await _context.Appointments
            .Include(a => a.Patient)
            .Where(a => a.DoctorId == doctor.Id
                        && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
            .ToListAsync(cancellationToken);

        if (upcomingAppointments.Count > 0)
        {
            var emailsByUserId = await _identityService.GetUserEmailsByIdsAsync(
                upcomingAppointments.Select(a => a.Patient.ApplicationUserId),
                cancellationToken);

            foreach (var appt in upcomingAppointments)
            {
                appt.Status = AppointmentStatus.Cancelled;
                emailsByUserId.TryGetValue(appt.Patient.ApplicationUserId, out var email);

                _context.OutboxMessages.Add(new OutboxMessage
                {
                    Type = OutboxMessageTypes.AppointmentCancelled,
                    Payload = JsonSerializer.Serialize(new AppointmentCancelledOutbox(
                        appt.Id,
                        doctor.Id,
                        appt.PatientId,
                        doctor.FullName,
                        appt.Patient.FullName,
                        email,
                        appt.AppointmentDateTime,
                        "Doctor profile removed"))
                });
            }
        }

        // Revoke active refresh tokens and lock out the linked identity account.
        await RefreshTokenRevocationHelper.RevokeAllActiveForUserAsync(
            _context, doctor.ApplicationUserId, _clock.UtcNow, saveChanges: false, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(doctor.ApplicationUserId))
            await _identityService.DeactivateUserAsync(doctor.ApplicationUserId);

        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.AvailableSlotsPrefix + request.DoctorId + ":", cancellationToken);

        return Result<bool>.Success(true);
    }
}
