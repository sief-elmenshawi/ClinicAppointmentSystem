using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;

namespace Clinic.Application.Features.Appointments.Commands.RescheduleAppointment;

public class RescheduleAppointmentCommandValidator : AbstractValidator<RescheduleAppointmentCommand>
{
    public RescheduleAppointmentCommandValidator(IClinicClock clock)
    {
        RuleFor(x => x.AppointmentId).GreaterThan(0);
        RuleFor(x => x.NewDateTime)
            .Must(dt => dt > clock.Now)
            .WithMessage(_ => AppMessages.AppointmentMustBeInFuture);
    }
}
