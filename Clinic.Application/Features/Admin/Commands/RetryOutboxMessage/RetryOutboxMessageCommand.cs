using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Admin.Commands.RetryOutboxMessage;

public record RetryOutboxMessageCommand(Guid Id) : IRequest<Result<bool>>;
