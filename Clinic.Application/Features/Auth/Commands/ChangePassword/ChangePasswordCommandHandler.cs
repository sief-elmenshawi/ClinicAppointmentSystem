using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.ChangePassword;

public class ChangePasswordCommandHandler : IRequestHandler<ChangePasswordCommand, Result<bool>>
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IIdentityService _identityService;

    public ChangePasswordCommandHandler(ICurrentUserService currentUserService, IIdentityService identityService)
    {
        _currentUserService = currentUserService;
        _identityService = identityService;
    }

    public async Task<Result<bool>> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(userId))
            return Result<bool>.Failure(AppMessages.Unauthorized, ErrorType.Unauthorized);

        var (succeeded, error) = await _identityService.ChangePasswordAsync(
            userId, request.CurrentPassword, request.NewPassword);

        return succeeded
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(error ?? AppMessages.UnexpectedError);
    }
}
