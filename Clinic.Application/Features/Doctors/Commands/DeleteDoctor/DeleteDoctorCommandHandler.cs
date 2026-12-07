using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.DeleteDoctor;

public class DeleteDoctorCommandHandler : IRequestHandler<DeleteDoctorCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly ICacheService _cache;

    public DeleteDoctorCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        ICacheService cache)
    {
        _context = context;
        _identityService = identityService;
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
        doctor.DeletedAt = DateTime.UtcNow;

        // Cancel upcoming Pending/Confirmed appointments for this doctor.
        var upcomingAppointments = await _context.Appointments
            .Where(a => a.DoctorId == doctor.Id
                        && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
            .ToListAsync(cancellationToken);

        foreach (var appt in upcomingAppointments)
        {
            appt.Status = AppointmentStatus.Cancelled;
        }

        // Revoke active refresh tokens and lock out the linked identity account.
        var activeTokens = await _context.RefreshTokens
            .Where(t => t.UserId == doctor.ApplicationUserId && !t.IsRevoked)
            .ToListAsync(cancellationToken);
        foreach (var token in activeTokens)
        {
            token.IsRevoked = true;
        }

        await _context.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(doctor.ApplicationUserId))
            await _identityService.DeactivateUserAsync(doctor.ApplicationUserId);

        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.AvailableSlotsPrefix + request.DoctorId + ":", cancellationToken);

        return Result<bool>.Success(true);
    }
}
