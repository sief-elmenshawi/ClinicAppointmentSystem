using Clinic.Application.Features.Patients.Commands.CreatePatient;
using Clinic.Application.Features.Patients.Queries.GetCurrentPatient;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic.API.Controllers;

public class PatientsController : ApiControllerBase
{
    public PatientsController(IMediator mediator) : base(mediator) { }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(CreatePatientCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var result = await Mediator.Send(new GetCurrentPatientQuery());
        return result.ToHttpResult();
    }
}
