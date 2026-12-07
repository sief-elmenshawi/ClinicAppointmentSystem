using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.RestoreDoctor;

public record RestoreDoctorCommand(int DoctorId) : IRequest<Result<bool>>;

public class RestoreDoctorCommandHandler : IRequestHandler<RestoreDoctorCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly ICacheService _cache;

    public RestoreDoctorCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        ICacheService cache)
    {
        _context = context;
        _identityService = identityService;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(RestoreDoctorCommand request, CancellationToken cancellationToken)
    {
        var doctor = await _context.Doctors
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (doctor is null)
            return Result<bool>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        if (!doctor.IsDeleted)
            return Result<bool>.Success(true);

        doctor.IsDeleted = false;
        doctor.DeletedAt = null;
        await _context.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(doctor.ApplicationUserId))
            await _identityService.ReactivateUserAsync(doctor.ApplicationUserId);

        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.AvailableSlotsPrefix + request.DoctorId + ":", cancellationToken);

        return Result<bool>.Success(true);
    }
}
