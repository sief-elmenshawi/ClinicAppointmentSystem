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

    public ResetPasswordCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public async Task<Result<bool>> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        var (succeeded, error) = await _identityService.ResetPasswordAsync(
            request.Email, request.Token, request.NewPassword);

        return succeeded
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(error ?? AppMessages.UnexpectedError);
    }
}
