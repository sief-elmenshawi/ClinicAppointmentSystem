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

    public async Task<Result<int>> Handle(CreatePatientCommand request, CancellationToken cancellationToken)
    {
        var (succeeded, userId, error) = await _identityService.CreateUserAsync(
            request.Email, request.Password, "Patient");

        if (!succeeded || string.IsNullOrWhiteSpace(userId))
            return Result<int>.Failure(error ?? AppMessages.FailedToCreateUserAccount);

        var patient = new Patient
        {
            FullName = request.FullName,
            ApplicationUserId = userId!,
            DateOfBirth = request.DateOfBirth,
            MedicalHistory = request.MedicalHistory
        };

        _context.Patients.Add(patient);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist patient record for identity user {UserId}. Rolling back identity user.", userId);
            try
            {
                await _identityService.DeleteUserAsync(userId!);
            }
            catch (Exception rollbackEx)
            {
                _logger.LogError(rollbackEx, "Failed to rollback identity user {UserId} after patient creation failure.", userId);
            }
            throw;
        }

        return Result<int>.Success(patient.Id);
    }
}
