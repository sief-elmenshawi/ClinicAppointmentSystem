using Clinic.Application.Interfaces;
using Clinic.Application.Features.Admin.Queries.GetAdminDashboard;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Clinic.API.Controllers;

[Authorize(Roles = "Admin")]
public class AdminDashboardController : ApiControllerBase
{
    private readonly IClinicClock _clock;

    public AdminDashboardController(IMediator mediator, IClinicClock clock) : base(mediator)
    {
        _clock = clock;
    }

    // GET /api/AdminDashboard?date=2026-09-12
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? date)
    {
        var targetDate = date ?? _clock.Today;
        var result = await Mediator.Send(new GetAdminDashboardQuery(targetDate));
        return result.ToHttpResult();
    }
}
