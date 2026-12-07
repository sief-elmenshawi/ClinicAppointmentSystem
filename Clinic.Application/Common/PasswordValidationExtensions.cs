using FluentValidation;

namespace Clinic.Application.Common;

public static class PasswordValidationExtensions
{
    public static IRuleBuilderOptions<T, string> ValidClinicPassword<T>(this IRuleBuilder<T, string> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty()
            .MinimumLength(6)
            .Matches(@"[A-Z]").WithMessage(_ => AppMessages.PasswordComplexity)
            .Matches(@"[a-z]").WithMessage(_ => AppMessages.PasswordComplexity)
            .Matches(@"\d").WithMessage(_ => AppMessages.PasswordComplexity);
    }
}
