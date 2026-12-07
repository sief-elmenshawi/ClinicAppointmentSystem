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
        var recipient = await NotificationRecipientHelper.ResolveRecipientAsync(
            _context, _currentUserService, cancellationToken);
        if (!recipient.IsSuccess)
            return Result<bool>.Failure(recipient.Error!, recipient.ErrorType);

        var (doctorId, patientId) = recipient.Value;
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
