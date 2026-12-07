using Clinic.Application.Features.Clinics.Commands.CreateClinic;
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
    [HttpPost]
    public async Task<IActionResult> Create(CreateClinicCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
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
