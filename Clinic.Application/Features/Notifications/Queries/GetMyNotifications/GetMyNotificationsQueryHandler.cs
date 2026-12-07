using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Notifications.Queries.GetMyNotifications;

public class GetMyNotificationsQueryHandler
    : IRequestHandler<GetMyNotificationsQuery, Result<NotificationsResultDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    public GetMyNotificationsQueryHandler(
        IApplicationDbContext context, ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<Result<NotificationsResultDto>> Handle(
        GetMyNotificationsQuery request, CancellationToken cancellationToken)
    {
        var currentUserId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(currentUserId))
            return Result<NotificationsResultDto>.Failure(AppMessages.Unauthorized, ErrorType.Forbidden);

        IQueryable<Domain.Entities.Notification>? query = null;

        if (_currentUserService.IsInRole("Doctor") || !_currentUserService.IsInRole("Patient"))
        {
            var doctor = await _context.Doctors
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.ApplicationUserId == currentUserId, cancellationToken);

            if (doctor is not null)
                query = _context.Notifications.AsNoTracking().Where(n => n.DoctorId == doctor.Id);
        }

        if (query is null)
        {
            var patient = await _context.Patients
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.ApplicationUserId == currentUserId, cancellationToken);

            if (patient is not null)
                query = _context.Notifications.AsNoTracking().Where(n => n.PatientId == patient.Id);
        }

        if (query is null)
        {
            var message = _currentUserService.IsInRole("Patient")
                ? AppMessages.NoPatientProfileLinked
                : AppMessages.DoctorProfileNotFound;
            return Result<NotificationsResultDto>.Failure(message, ErrorType.NotFound);
        }

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(50)
            .Select(n => new NotificationDto(
                n.Id, n.Type, n.Message, n.AppointmentId, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);

        var unreadCount = await query.CountAsync(n => !n.IsRead, cancellationToken);

        return Result<NotificationsResultDto>.Success(new NotificationsResultDto(unreadCount, items));
    }
}
