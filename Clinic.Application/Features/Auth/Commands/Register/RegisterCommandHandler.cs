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
        // Role is intentionally fixed to "Patient" for public registration.
        var (succeeded, userId, error) = await _identityService.CreateUserAsync(
            request.Email, request.Password, "Patient");

        if (!succeeded || string.IsNullOrWhiteSpace(userId))
            return Result<int>.Failure(error ?? AppMessages.RegistrationFailed);

        var patient = new Patient
        {
            FullName = request.FullName,
            ApplicationUserId = userId!,
            DateOfBirth = request.DateOfBirth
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
                _logger.LogError(rollbackEx, "Failed to rollback identity user {UserId} after patient registration failure.", userId);
            }
            throw;
        }

        return Result<int>.Success(patient.Id);
    }
}
