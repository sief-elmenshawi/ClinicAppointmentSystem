using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;

namespace Clinic.Application.Features.Appointments.Commands.CreateAppointment;

public class CreateAppointmentCommandValidator : AbstractValidator<CreateAppointmentCommand>
{
    public CreateAppointmentCommandValidator(IClinicClock clock)
    {
        RuleFor(x => x.DoctorId).GreaterThan(0);
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.AppointmentDateTime)
            .Must(dt => dt > clock.Now)
            .WithMessage(_ => AppMessages.AppointmentMustBeInFuture);
    }
}
