using Clinic.Application.Common;
using Clinic.Application.Features.Doctors.Commands.AddUnavailability;
using Clinic.Application.Features.Doctors.Commands.AddWorkingHour;
using Clinic.Application.Features.Doctors.Commands.CreateDoctor;
using Clinic.Application.Features.Doctors.Commands.DeleteDoctor;
using Clinic.Application.Features.Doctors.Commands.DeleteUnavailability;
using Clinic.Application.Features.Doctors.Commands.DeleteWorkingHour;
using Clinic.Application.Features.Doctors.Commands.RestoreDoctor;
using Clinic.Application.Features.Doctors.Commands.UpdateCurrentDoctor;
using Clinic.Application.Features.Doctors.Commands.UpdateDoctor;
using Clinic.Application.Features.Doctors.Queries.GetAllDoctors;
using Clinic.Application.Features.Doctors.Queries.GetAvailableSlots;
using Clinic.Application.Features.Doctors.Queries.GetCurrentDoctor;
using Clinic.Application.Features.Doctors.Queries.GetDeletedDoctors;
using Clinic.Application.Features.Doctors.Queries.GetDoctorRatings;
using Clinic.Application.Features.Doctors.Queries.GetDoctorsBySpecialization;
using Clinic.Application.Features.Doctors.Queries.GetDoctorUnavailabilities;
using Clinic.Application.Features.Doctors.Queries.GetDoctorWorkingHours;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

public class DoctorsController : ApiControllerBase
{
    public DoctorsController(IMediator mediator) : base(mediator) { }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateDoctorCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateDoctorCommand command)
    {
        if (id != command.DoctorId)
            return BadRequest(AppMessages.DoctorIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [Authorize(Roles = "Doctor")]
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var result = await Mediator.Send(new GetCurrentDoctorQuery());
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Doctor")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe(UpdateCurrentDoctorCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetAllDoctorsQuery(pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("deleted")]
    public async Task<IActionResult> GetDeleted([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetDeletedDoctorsQuery(pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("{doctorId:int}/working-hours")]
    public async Task<IActionResult> GetWorkingHours(int doctorId)
    {
        var result = await Mediator.Send(new GetDoctorWorkingHoursQuery(doctorId));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost("{doctorId:int}/working-hours")]
    public async Task<IActionResult> AddWorkingHour(int doctorId, AddWorkingHourCommand command)
    {
        if (doctorId != command.DoctorId)
            return BadRequest(AppMessages.DoctorIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpDelete("{doctorId:int}/working-hours/{workingHourId:int}")]
    public async Task<IActionResult> DeleteWorkingHour(int doctorId, int workingHourId)
    {
        var result = await Mediator.Send(new DeleteWorkingHourCommand(doctorId, workingHourId));
        return result.ToHttpActionResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("{doctorId:int}/available-slots")]
    public async Task<IActionResult> GetAvailableSlots(int doctorId, [FromQuery] DateOnly date)
    {
        var result = await Mediator.Send(new GetAvailableSlotsQuery(doctorId, date));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await Mediator.Send(new DeleteDoctorCommand(id));
        return result.ToHttpActionResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost("{id:int}/restore")]
    public async Task<IActionResult> Restore(int id)
    {
        var result = await Mediator.Send(new RestoreDoctorCommand(id));
        return result.ToHttpActionResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("by-specialization/{specializationId:int}")]
    public async Task<IActionResult> GetBySpecialization(
        int specializationId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetDoctorsBySpecializationQuery(specializationId, pageNumber, pageSize));
        return result.ToHttpResult();
    }

    [AllowAnonymous]
    [EnableRateLimiting("PublicReadPolicy")]
    [HttpGet("{doctorId:int}/ratings")]
    public async Task<IActionResult> GetRatings(int doctorId)
    {
        var result = await Mediator.Send(new GetDoctorRatingsQuery(doctorId));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin,Doctor")]
    [HttpGet("{doctorId:int}/unavailability")]
    public async Task<IActionResult> GetUnavailabilities(int doctorId)
    {
        var result = await Mediator.Send(new GetDoctorUnavailabilitiesQuery(doctorId));
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost("{doctorId:int}/unavailability")]
    public async Task<IActionResult> AddUnavailability(int doctorId, AddUnavailabilityCommand command)
    {
        if (doctorId != command.DoctorId)
            return BadRequest(AppMessages.DoctorIdMismatch);

        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpDelete("{doctorId:int}/unavailability/{unavailabilityId:int}")]
    public async Task<IActionResult> DeleteUnavailability(int doctorId, int unavailabilityId)
    {
        var result = await Mediator.Send(new DeleteUnavailabilityCommand(doctorId, unavailabilityId));
        return result.ToHttpActionResult();
    }
}
