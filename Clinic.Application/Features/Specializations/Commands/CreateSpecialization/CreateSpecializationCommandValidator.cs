using Clinic.Application.Common;
using FluentValidation;

namespace Clinic.Application.Features.Specializations.Commands.CreateSpecialization;

public class CreateSpecializationCommandValidator : AbstractValidator<CreateSpecializationCommand>
{
    public CreateSpecializationCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage(_ => AppMessages.SpecializationNameRequired)
            .MaximumLength(100);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0);
    }
}
