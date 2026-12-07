using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.ResetPassword;

public record ResetPasswordCommand(string Email, string Token, string NewPassword) : IRequest<Result<bool>>;

public class ResetPasswordCommandValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Token).NotEmpty();
        RuleFor(x => x.NewPassword).ValidClinicPassword();
    }
}

public class ResetPasswordCommandHandler : IRequestHandler<ResetPasswordCommand, Result<bool>>
{
    private readonly IIdentityService _identityService;
    private readonly IApplicationDbContext _context;
    private readonly IClinicClock _clock;

    public ResetPasswordCommandHandler(
        IIdentityService identityService,
        IApplicationDbContext context,
        IClinicClock clock)
    {
        _identityService = identityService;
        _context = context;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        var (succeeded, error) = await _identityService.ResetPasswordAsync(
            request.Email, request.Token, request.NewPassword);

        if (!succeeded)
            return Result<bool>.Failure(error ?? AppMessages.UnexpectedError);

        var userId = await _identityService.GetUserIdByEmailAsync(request.Email);
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await RefreshTokenRevocationHelper.RevokeAllActiveForUserAsync(
                _context, userId, _clock.UtcNow, saveChanges: true, cancellationToken);
        }

        return Result<bool>.Success(true);
    }
}
