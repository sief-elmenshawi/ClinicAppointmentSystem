using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using FluentValidation;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.ForgotPassword;

public record ForgotPasswordCommand(string Email) : IRequest<Result<bool>>;

public class ForgotPasswordCommandValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
    }
}

public class ForgotPasswordCommandHandler : IRequestHandler<ForgotPasswordCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;

    public ForgotPasswordCommandHandler(IApplicationDbContext context, IIdentityService identityService)
    {
        _context = context;
        _identityService = identityService;
    }

    public async Task<Result<bool>> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var token = await _identityService.GeneratePasswordResetTokenAsync(request.Email);
        if (!string.IsNullOrWhiteSpace(token))
        {
            _context.OutboxMessages.Add(new OutboxMessage
            {
                Type = OutboxMessageTypes.PasswordReset,
                Payload = JsonSerializer.Serialize(new PasswordResetOutbox(request.Email, token))
            });
            await _context.SaveChangesAsync(cancellationToken);
        }

        // Always return success to prevent user enumeration.
        return Result<bool>.Success(true);
    }
}
