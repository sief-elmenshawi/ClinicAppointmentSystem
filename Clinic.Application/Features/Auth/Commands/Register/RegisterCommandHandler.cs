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

    public Task<Result<int>> Handle(RegisterCommand request, CancellationToken cancellationToken)
    {
        // Role is intentionally fixed to "Patient" for public registration.
        return IdentityAccountHelper.ProvisionUserWithProfileAsync(
            _context,
            _identityService,
            _logger,
            request.Email,
            request.Password,
            "Patient",
            AppMessages.RegistrationFailed,
            userId => new Patient
            {
                FullName = request.FullName,
                ApplicationUserId = userId,
                DateOfBirth = request.DateOfBirth
            },
            p => p.Id,
            cancellationToken);
    }
}
