using FluentValidation;
using Clinic.Application.Common;

namespace Clinic.Application.Features.Doctors.Commands.AddWorkingHour;

public class AddWorkingHourCommandValidator : AbstractValidator<AddWorkingHourCommand>
{
    public AddWorkingHourCommandValidator()
    {
        RuleFor(x => x.DoctorId).GreaterThan(0);

        RuleFor(x => x.StartTime)
            .GreaterThanOrEqualTo(TimeSpan.Zero);

        RuleFor(x => x.EndTime)
            .GreaterThan(x => x.StartTime)
            .WithMessage(_ => AppMessages.EndTimeAfterStart)
            .LessThanOrEqualTo(TimeSpan.FromHours(24));

        RuleFor(x => x.SlotDurationMinutes)
            .InclusiveBetween(10, 120)
            .WithMessage(_ => AppMessages.SlotDurationRange);
    }
}
