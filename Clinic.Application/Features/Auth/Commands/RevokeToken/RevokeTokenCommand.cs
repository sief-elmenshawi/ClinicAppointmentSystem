using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.RevokeToken;

public record RevokeTokenCommand(string RefreshToken) : IRequest<Result<bool>>;
