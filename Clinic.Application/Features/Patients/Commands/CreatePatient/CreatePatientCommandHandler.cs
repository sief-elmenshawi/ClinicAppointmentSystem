using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Clinic.Application.Features.Patients.Commands.CreatePatient;

public class CreatePatientCommandHandler : IRequestHandler<CreatePatientCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly ILogger<CreatePatientCommandHandler> _logger;

    public CreatePatientCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        ILogger<CreatePatientCommandHandler> logger)
    {
        _context = context;
        _identityService = identityService;
        _logger = logger;
    }

    public Task<Result<int>> Handle(CreatePatientCommand request, CancellationToken cancellationToken)
    {
        return IdentityAccountHelper.ProvisionUserWithProfileAsync(
            _context,
            _identityService,
            _logger,
            request.Email,
            request.Password,
            "Patient",
            AppMessages.FailedToCreateUserAccount,
            userId => new Patient
            {
                FullName = request.FullName,
                ApplicationUserId = userId,
                DateOfBirth = request.DateOfBirth,
                MedicalHistory = request.MedicalHistory
            },
            p => p.Id,
            cancellationToken);
    }
}
