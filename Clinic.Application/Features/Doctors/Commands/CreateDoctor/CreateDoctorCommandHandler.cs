using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clinic.Application.Features.Doctors.Commands.CreateDoctor;

public class CreateDoctorCommandHandler : IRequestHandler<CreateDoctorCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly ILogger<CreateDoctorCommandHandler> _logger;
    private readonly ICacheService _cache;

    public CreateDoctorCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        ILogger<CreateDoctorCommandHandler> logger,
        ICacheService cache)
    {
        _context = context;
        _identityService = identityService;
        _logger = logger;
        _cache = cache;
    }

    public async Task<Result<int>> Handle(CreateDoctorCommand request, CancellationToken cancellationToken)
    {
        var specializationExists = await _context.Specializations
            .AnyAsync(s => s.Id == request.SpecializationId, cancellationToken);

        if (!specializationExists)
            return Result<int>.Failure(AppMessages.SpecializationNotFound, ErrorType.NotFound);

        var (succeeded, userId, error) = await _identityService.CreateUserAsync(
            request.Email, request.Password, "Doctor");

        if (!succeeded || string.IsNullOrWhiteSpace(userId))
            return Result<int>.Failure(error ?? AppMessages.FailedToCreateUserAccount);

        var doctor = new Doctor
        {
            FullName = request.FullName,
            ApplicationUserId = userId!,
            SpecializationId = request.SpecializationId,
            ConsultationFee = request.ConsultationFee,
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim()
        };

        _context.Doctors.Add(doctor);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist doctor record for identity user {UserId}. Rolling back identity user.", userId);
            try
            {
                await _identityService.DeleteUserAsync(userId!);
            }
            catch (Exception rollbackEx)
            {
                _logger.LogError(rollbackEx, "Failed to rollback identity user {UserId} after doctor creation failure.", userId);
            }
            throw;
        }

        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);
        return Result<int>.Success(doctor.Id);
    }
}
