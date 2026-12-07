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
        var recipient = await NotificationRecipientHelper.ResolveRecipientAsync(
            _context, _currentUserService, cancellationToken);
        if (!recipient.IsSuccess)
            return Result<NotificationsResultDto>.Failure(recipient.Error!, recipient.ErrorType);

        var (doctorId, patientId) = recipient.Value;
        var query = _context.Notifications
            .AsNoTracking()
            .Where(n => doctorId != null ? n.DoctorId == doctorId : n.PatientId == patientId);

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
