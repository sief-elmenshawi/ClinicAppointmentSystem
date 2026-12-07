using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.ConfirmEmail;

public record ConfirmEmailCommand(string UserId, string Token) : IRequest<Result<bool>>;

public class ConfirmEmailCommandValidator : AbstractValidator<ConfirmEmailCommand>
{
    public ConfirmEmailCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty();
    }
}

public class ConfirmEmailCommandHandler : IRequestHandler<ConfirmEmailCommand, Result<bool>>
{
    private readonly IIdentityService _identityService;

    public ConfirmEmailCommandHandler(IIdentityService identityService)
    {
        _identityService = identityService;
    }

    public async Task<Result<bool>> Handle(ConfirmEmailCommand request, CancellationToken cancellationToken)
    {
        var (succeeded, error) = await _identityService.ConfirmEmailAsync(request.UserId, request.Token);
        return succeeded
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(error ?? AppMessages.UnexpectedError);
    }
}
