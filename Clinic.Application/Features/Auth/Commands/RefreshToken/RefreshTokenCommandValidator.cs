using Clinic.Application.Common;
using FluentValidation;

namespace Clinic.Application.Features.Auth.Commands.RefreshToken;

public class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
{
    public RefreshTokenCommandValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty()
            .WithMessage(_ => AppMessages.RefreshTokenRequired);
    }
}
