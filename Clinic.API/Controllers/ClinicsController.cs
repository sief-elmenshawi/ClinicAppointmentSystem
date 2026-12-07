using Clinic.Application.Features.Clinics.Commands.CreateClinic;
using Clinic.Application.Features.Clinics.Commands.DeleteClinic;
using Clinic.Application.Features.Clinics.Commands.UpdateClinic;
using Clinic.Application.Features.Clinics.Queries.GetAllClinics;
using Clinic.Application.Features.Clinics.Queries.GetClinicDay;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

public class ClinicsController : ApiControllerBase
{
    public ClinicsController(IMediator mediator) : base(mediator) { }

    // GET /api/clinics
    [HttpGet]
    [EnableRateLimiting("PublicReadPolicy")]
    public async Task<IActionResult> GetAll()
    {
        var result = await Mediator.Send(new GetAllClinicsQuery());
        return result.ToHttpResult();
    }

    // POST /api/clinics
    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateClinicCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    // PUT /api/clinics/{id}
    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateClinicRequest request)
    {
        var result = await Mediator.Send(new UpdateClinicCommand(id, request.Name));
        return result.ToHttpActionResult();
    }

    // DELETE /api/clinics/{id}
    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await Mediator.Send(new DeleteClinicCommand(id));
        return result.ToHttpActionResult();
    }

    // GET /api/clinics/day?date=2026-09-12&clinicId=1&specializationId=2
    [HttpGet("day")]
    [EnableRateLimiting("PublicReadPolicy")]
    public async Task<IActionResult> GetDay(
        [FromQuery] DateOnly date,
        [FromQuery] int? clinicId,
        [FromQuery] int? specializationId)
    {
        var result = await Mediator.Send(new GetClinicDayQuery(date, clinicId, specializationId));
        return result.ToHttpResult();
    }
}

public record UpdateClinicRequest(string Name);
