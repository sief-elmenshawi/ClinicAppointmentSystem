using Clinic.Application.Common;
using Clinic.Application.Features.Appointments.Commands.CancelAppointment;
using Clinic.Application.Features.Appointments.Commands.CompleteAppointment;
using Clinic.Application.Features.Appointments.Commands.ConfirmAppointment;
using Clinic.Application.Features.Appointments.Commands.CreateAppointment;
using Clinic.Application.Features.Appointments.Commands.MarkNoShow;
using Clinic.Application.Features.Appointments.Commands.RateDoctor;
using Clinic.Application.Features.Appointments.Commands.RescheduleAppointment;
using Clinic.Application.Features.Appointments.Queries.GetAllAppointments;
using Clinic.Application.Features.Appointments.Queries.GetAppointmentById;
using Clinic.Application.Features.Appointments.Queries.GetDoctorAppointments;
using Clinic.Application.Features.Appointments.Queries.GetPatientAppointments;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

[Authorize]
public class AppointmentsController : ApiControllerBase
{
    public AppointmentsController(IMediator mediator) : base(mediator) { }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] int? clinicId,
        [FromQuery] int? doctorId,
        [FromQuery] AppointmentStatus? status,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetAllAppointmentsQuery(
            fromDate, toDate, clinicId, doctorId, status, pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var result = await Mediator.Send(new GetAppointmentByIdQuery(id));
        return result.ToHttpResult();
    }

    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateAppointmentCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Doctor")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}/complete")]
    public async Task<IActionResult> Complete(int id, CompleteAppointmentCommand command)
    {
        if (id != command.AppointmentId)
            return BadRequest(AppMessages.AppointmentIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpDelete("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        var result = await Mediator.Send(new CancelAppointmentCommand(id));
        return result.ToHttpActionResult();
    }

    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}/reschedule")]
    public async Task<IActionResult> Reschedule(int id, RescheduleAppointmentCommand command)
    {
        if (id != command.AppointmentId)
            return BadRequest(AppMessages.AppointmentIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [Authorize(Roles = "Doctor")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}/confirm")]
    public async Task<IActionResult> Confirm(int id)
    {
        var result = await Mediator.Send(new ConfirmAppointmentCommand(id));
        return result.ToHttpActionResult();
    }

    [Authorize(Roles = "Doctor")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}/no-show")]
    public async Task<IActionResult> MarkNoShow(int id)
    {
        var result = await Mediator.Send(new MarkNoShowCommand(id));
        return result.ToHttpActionResult();
    }

    [HttpGet("doctor/{doctorId:int}")]
    public async Task<IActionResult> GetDoctorAppointments(
        int doctorId,
        [FromQuery] DateOnly? date,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10)
    {
        var result = await Mediator.Send(new GetDoctorAppointmentsQuery(doctorId, date, pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [HttpGet("patient/{patientId:int}")]
    public async Task<IActionResult> GetPatientAppointments(
        int patientId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetPatientAppointmentsQuery(patientId, pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost("{id:int}/rate")]
    public async Task<IActionResult> Rate(int id, RateDoctorCommand command)
    {
        if (id != command.AppointmentId)
            return BadRequest(AppMessages.AppointmentIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }
}
