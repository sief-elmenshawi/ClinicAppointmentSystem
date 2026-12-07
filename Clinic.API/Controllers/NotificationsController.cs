using Clinic.Application.Features.Notifications.Commands.MarkNotificationsRead;
using Clinic.Application.Features.Notifications.Queries.GetMyNotifications;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

[Authorize(Roles = "Doctor,Patient")]
public class NotificationsController : ApiControllerBase
{
    public NotificationsController(IMediator mediator) : base(mediator) { }

    // GET /api/notifications
    [HttpGet]
    public async Task<IActionResult> GetMine()
    {
        var result = await Mediator.Send(new GetMyNotificationsQuery());
        return result.ToHttpResult();
    }

    // PUT /api/notifications/read-all
    [EnableRateLimiting("AuthenticatedWritePolicy")]
    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        var result = await Mediator.Send(new MarkNotificationsReadCommand());
        return result.ToHttpActionResult();
    }
}
