using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.ChangePassword;

public record ChangePasswordCommand(string CurrentPassword, string NewPassword) : IRequest<Result<bool>>;
