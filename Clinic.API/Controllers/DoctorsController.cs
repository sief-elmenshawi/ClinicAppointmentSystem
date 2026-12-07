using Clinic.Application.Common;
using Clinic.Application.Features.Doctors.Commands.AddUnavailability;
using Clinic.Application.Features.Doctors.Commands.AddWorkingHour;
using Clinic.Application.Features.Doctors.Commands.CreateDoctor;
using Clinic.Application.Features.Doctors.Commands.DeleteDoctor;
using Clinic.Application.Features.Doctors.Queries.GetAllDoctors;
using Clinic.Application.Features.Doctors.Queries.GetAvailableSlots;
using Clinic.Application.Features.Doctors.Queries.GetCurrentDoctor;
using Clinic.Application.Features.Doctors.Queries.GetDoctorRatings;
using Clinic.Application.Features.Doctors.Queries.GetDoctorsBySpecialization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

public class DoctorsController : ApiControllerBase
{
    public DoctorsController(IMediator mediator) : base(mediator) { }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateDoctorCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Doctor")]
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var result = await Mediator.Send(new GetCurrentDoctorQuery());
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetAllDoctorsQuery(pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{doctorId}/working-hours")]
    public async Task<IActionResult> AddWorkingHour(int doctorId, AddWorkingHourCommand command)
    {
        if (doctorId != command.DoctorId)
            return BadRequest(AppMessages.DoctorIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("{doctorId}/available-slots")]
    public async Task<IActionResult> GetAvailableSlots(int doctorId, [FromQuery] DateOnly date)
    {
        var result = await Mediator.Send(new GetAvailableSlotsQuery(doctorId, date));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await Mediator.Send(new DeleteDoctorCommand(id));
        return result.ToHttpActionResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("by-specialization/{specializationId}")]
    public async Task<IActionResult> GetBySpecialization(int specializationId)
    {
        var result = await Mediator.Send(new GetDoctorsBySpecializationQuery(specializationId));
        return result.ToHttpResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("{doctorId}/ratings")]
    public async Task<IActionResult> GetRatings(int doctorId)
    {
        var result = await Mediator.Send(new GetDoctorRatingsQuery(doctorId));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{doctorId}/unavailability")]
    public async Task<IActionResult> AddUnavailability(int doctorId, AddUnavailabilityCommand command)
    {
        if (doctorId != command.DoctorId)
            return BadRequest(AppMessages.DoctorIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }
}
