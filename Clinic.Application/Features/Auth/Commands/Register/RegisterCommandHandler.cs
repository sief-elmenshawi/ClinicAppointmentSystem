using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Clinic.Application.Features.Auth.Commands.Register;

public class RegisterCommandHandler : IRequestHandler<RegisterCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly ILogger<RegisterCommandHandler> _logger;

    public RegisterCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        ILogger<RegisterCommandHandler> logger)
    {
        _context = context;
        _identityService = identityService;
        _logger = logger;
    }

    public async Task<Result<int>> Handle(RegisterCommand request, CancellationToken cancellationToken)
    {
        string? createdUserId = null;

        // Role is intentionally fixed to "Patient" for public registration.
        var result = await IdentityAccountHelper.ProvisionUserWithProfileAsync(
            _context,
            _identityService,
            _logger,
            request.Email,
            request.Password,
            "Patient",
            AppMessages.RegistrationFailed,
            userId =>
            {
                createdUserId = userId;
                return new Patient
                {
                    FullName = request.FullName,
                    ApplicationUserId = userId,
                    DateOfBirth = request.DateOfBirth
                };
            },
            p => p.Id,
            cancellationToken);

        if (result.IsSuccess && !string.IsNullOrWhiteSpace(createdUserId))
        {
            var token = await _identityService.GenerateEmailConfirmationTokenAsync(createdUserId);
            if (!string.IsNullOrWhiteSpace(token))
            {
                _context.OutboxMessages.Add(new OutboxMessage
                {
                    Type = OutboxMessageTypes.EmailVerification,
                    Payload = JsonSerializer.Serialize(new EmailVerificationOutbox(
                        createdUserId, request.Email, request.FullName, token))
                });
                await _context.SaveChangesAsync(cancellationToken);
            }
        }

        return result;
    }
}
