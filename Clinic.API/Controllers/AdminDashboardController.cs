using Clinic.Application.Features.Admin.Commands.RetryOutboxMessage;
using Clinic.Application.Features.Admin.Queries.GetAdminDashboard;
using Clinic.Application.Features.Admin.Queries.GetAuditLogs;
using Clinic.Application.Features.Admin.Queries.GetOutboxDeadLetters;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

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

    // GET /api/AdminDashboard/audit-logs
    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? userId,
        [FromQuery] string? requestName,
        [FromQuery] bool? isSuccessful,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetAuditLogsQuery(
            userId, requestName, isSuccessful, pageNumber, pageSize));
        return result.ToHttpResult();
    }

    // GET /api/AdminDashboard/outbox-dead-letters
    [HttpGet("outbox-dead-letters")]
    public async Task<IActionResult> GetOutboxDeadLetters([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        var result = await Mediator.Send(new GetOutboxDeadLettersQuery(pageNumber, pageSize));
        return result.ToHttpResult();
    }

    // POST /api/AdminDashboard/outbox/{id}/retry
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPost("outbox/{id:guid}/retry")]
    public async Task<IActionResult> RetryOutboxMessage(Guid id)
    {
        var result = await Mediator.Send(new RetryOutboxMessageCommand(id));
        return result.ToHttpActionResult();
    }
}
