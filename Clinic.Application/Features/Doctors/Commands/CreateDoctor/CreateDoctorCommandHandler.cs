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

        var result = await IdentityAccountHelper.ProvisionUserWithProfileAsync(
            _context,
            _identityService,
            _logger,
            request.Email,
            request.Password,
            "Doctor",
            AppMessages.FailedToCreateUserAccount,
            userId => new Doctor
            {
                FullName = request.FullName,
                ApplicationUserId = userId,
                SpecializationId = request.SpecializationId,
                ConsultationFee = request.ConsultationFee,
                PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim()
            },
            d => d.Id,
            cancellationToken);

        if (result.IsSuccess)
            await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);

        return result;
    }
}
