using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Notifications.Commands.MarkNotificationsRead;

public class MarkNotificationsReadCommandHandler
    : IRequestHandler<MarkNotificationsReadCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly IClinicClock _clock;

    public MarkNotificationsReadCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        IClinicClock clock)
    {
        _context = context;
        _currentUserService = currentUserService;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(
        MarkNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        var currentUserId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(currentUserId))
            return Result<bool>.Failure(AppMessages.Unauthorized, ErrorType.Forbidden);

        int? doctorId = null;
        int? patientId = null;

        if (_currentUserService.IsInRole("Doctor") || !_currentUserService.IsInRole("Patient"))
        {
            doctorId = await _context.Doctors
                .AsNoTracking()
                .Where(d => d.ApplicationUserId == currentUserId)
                .Select(d => (int?)d.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (doctorId is null)
        {
            patientId = await _context.Patients
                .AsNoTracking()
                .Where(p => p.ApplicationUserId == currentUserId)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (doctorId is null && patientId is null)
        {
            var message = _currentUserService.IsInRole("Patient")
                ? AppMessages.NoPatientProfileLinked
                : AppMessages.DoctorProfileNotFound;
            return Result<bool>.Failure(message, ErrorType.NotFound);
        }

        var readAt = _clock.UtcNow;
        if (DbExceptionHelper.IsRelationalProvider(_context))
        {
            await _context.Notifications
                .IgnoreQueryFilters()
                .Where(n => !n.IsRead && (doctorId != null ? n.DoctorId == doctorId : n.PatientId == patientId))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.ReadAt, readAt),
                    cancellationToken);
        }
        else
        {
            var unread = await _context.Notifications
                .Where(n => !n.IsRead && (doctorId != null ? n.DoctorId == doctorId : n.PatientId == patientId))
                .ToListAsync(cancellationToken);

            foreach (var n in unread)
            {
                n.IsRead = true;
                n.ReadAt = readAt;
            }

            if (unread.Count > 0)
                await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<bool>.Success(true);
    }
}
