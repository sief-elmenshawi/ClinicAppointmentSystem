using Clinic.Application.Features.Specializations.Commands.CreateSpecialization;
using Clinic.Application.Features.Specializations.Commands.DeleteSpecialization;
using Clinic.Application.Features.Specializations.Commands.UpdateSpecialization;
using Clinic.Application.Features.Specializations.Queries.GetAllSpecializations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

public class SpecializationsController : ApiControllerBase
{
    public SpecializationsController(IMediator mediator) : base(mediator) { }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateSpecializationCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateSpecializationRequest request)
    {
        var result = await Mediator.Send(new UpdateSpecializationCommand(id, request.Name, request.DepartmentId));
        return result.ToHttpActionResult();
    }

    [Authorize(Roles = "Admin")]
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await Mediator.Send(new DeleteSpecializationCommand(id));
        return result.ToHttpActionResult();
    }

    [HttpGet]
    [EnableRateLimiting("PublicReadPolicy")]
    public async Task<IActionResult> GetAll([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10)
    {
        var result = await Mediator.Send(new GetAllSpecializationsQuery(pageNumber, pageSize));
        return result.ToHttpResult();
    }
}

public record UpdateSpecializationRequest(string Name, int DepartmentId);
