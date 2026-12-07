using Clinic.Application.Features.Auth.Commands.ChangePassword;
using Clinic.Application.Features.Auth.Commands.ConfirmEmail;
using Clinic.Application.Features.Auth.Commands.ForgotPassword;
using Clinic.Application.Features.Auth.Commands.Login;
using Clinic.Application.Features.Auth.Commands.RefreshToken;
using Clinic.Application.Features.Auth.Commands.Register;
using Clinic.Application.Features.Auth.Commands.ResetPassword;
using Clinic.Application.Features.Auth.Commands.RevokeToken;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Clinic.API.Controllers;

[EnableRateLimiting("AuthPolicy")]
public class AuthController : ApiControllerBase
{
    public AuthController(IMediator mediator) : base(mediator) { }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshTokenCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpResult();
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RevokeTokenCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterCommand command)
    {
        var result = await Mediator.Send(command);
        return result.IsSuccess ? Ok(new { patientId = result.Value }) : result.ToHttpResult();
    }

    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordCommand command)
    {
        var result = await Mediator.Send(command);
        return result.ToHttpActionResult();
    }
}
