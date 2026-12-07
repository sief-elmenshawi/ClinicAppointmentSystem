using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Admin.Queries.GetOutboxDeadLetters;

public record OutboxDeadLetterDto(
    Guid Id,
    string Type,
    int Attempts,
    string? Error,
    DateTime OccurredOnUtc);

public record GetOutboxDeadLettersQuery(int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PagedResult<OutboxDeadLetterDto>>>;
