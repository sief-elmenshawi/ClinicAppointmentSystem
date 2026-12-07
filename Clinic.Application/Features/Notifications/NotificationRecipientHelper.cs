using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Notifications;

public static class NotificationRecipientHelper
{
    public static async Task<Result<(int? DoctorId, int? PatientId)>> ResolveRecipientAsync(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        CancellationToken cancellationToken)
    {
        var currentUserId = currentUserService.UserId;
        if (string.IsNullOrEmpty(currentUserId))
            return Result<(int?, int?)>.Failure(AppMessages.Unauthorized, ErrorType.Forbidden);

        if (currentUserService.IsInRole("Doctor") || !currentUserService.IsInRole("Patient"))
        {
            var doctorId = await context.Doctors
                .AsNoTracking()
                .Where(d => d.ApplicationUserId == currentUserId)
                .Select(d => (int?)d.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (doctorId is not null)
                return Result<(int?, int?)>.Success((doctorId, null));
        }

        var patientId = await context.Patients
            .AsNoTracking()
            .Where(p => p.ApplicationUserId == currentUserId)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (patientId is not null)
            return Result<(int?, int?)>.Success((null, patientId));

        var message = currentUserService.IsInRole("Patient")
            ? AppMessages.NoPatientProfileLinked
            : AppMessages.DoctorProfileNotFound;
        return Result<(int?, int?)>.Failure(message, ErrorType.NotFound);
    }
}
