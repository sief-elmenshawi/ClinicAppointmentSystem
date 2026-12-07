using Clinic.Application.Interfaces;
using FluentValidation;

namespace Clinic.Application.Features.Doctors.Commands.AddUnavailability;

public class AddUnavailabilityCommandValidator : AbstractValidator<AddUnavailabilityCommand>
{
    public AddUnavailabilityCommandValidator(IClinicClock clock)
    {
        RuleFor(x => x.DoctorId).GreaterThan(0);
        RuleFor(x => x.Date).Must(date => date >= clock.Today);
        RuleFor(x => x.Reason).MaximumLength(300);
    }
}
