using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.ChangePassword;

public class ChangePasswordCommandHandler : IRequestHandler<ChangePasswordCommand, Result<bool>>
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IIdentityService _identityService;
    private readonly IApplicationDbContext _context;
    private readonly IClinicClock _clock;

    public ChangePasswordCommandHandler(
        ICurrentUserService currentUserService,
        IIdentityService identityService,
        IApplicationDbContext context,
        IClinicClock clock)
    {
        _currentUserService = currentUserService;
        _identityService = identityService;
        _context = context;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(userId))
            return Result<bool>.Failure(AppMessages.Unauthorized, ErrorType.Unauthorized);

        var (succeeded, error) = await _identityService.ChangePasswordAsync(
            userId, request.CurrentPassword, request.NewPassword);

        if (!succeeded)
            return Result<bool>.Failure(error ?? AppMessages.UnexpectedError);

        await RefreshTokenRevocationHelper.RevokeAllActiveForUserAsync(
            _context, userId, _clock.UtcNow, saveChanges: true, cancellationToken);

        return Result<bool>.Success(true);
    }
}
