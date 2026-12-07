using Clinic.Application.Common;
using FluentValidation;

namespace Clinic.Application.Features.Clinics.Commands.CreateClinic;

public class CreateClinicCommandValidator : AbstractValidator<CreateClinicCommand>
{
    public CreateClinicCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => AppMessages.ClinicNameRequired)
            .MaximumLength(100);

        RuleForEach(x => x.SpecializationNames)
            .NotEmpty().WithMessage(_ => AppMessages.SpecializationNameRequired)
            .MaximumLength(100);

        RuleFor(x => x.SpecializationNames)
            .Must(names =>
            {
                if (names is null || names.Count == 0) return true;
                var trimmed = names.Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n.Trim())
                    .ToList();
                return trimmed.Count == trimmed.Distinct(StringComparer.OrdinalIgnoreCase).Count();
            })
            .WithMessage(_ => AppMessages.DuplicateSpecializationInRequest);
    }
}
