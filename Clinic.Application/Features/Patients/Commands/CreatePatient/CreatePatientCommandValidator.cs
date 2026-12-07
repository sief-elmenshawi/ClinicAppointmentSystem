using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;

namespace Clinic.Application.Features.Patients.Commands.CreatePatient;

public class CreatePatientCommandValidator : AbstractValidator<CreatePatientCommand>
{
    public CreatePatientCommandValidator(IClinicClock clock)
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).ValidClinicPassword();
        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob < clock.UtcNow)
            .WithMessage(_ => AppMessages.DateOfBirthMustBePast);
    }
}
