using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.DeleteUnavailability;

public record DeleteUnavailabilityCommand(int DoctorId, int UnavailabilityId) : IRequest<Result<bool>>;

public class DeleteUnavailabilityCommandHandler : IRequestHandler<DeleteUnavailabilityCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public DeleteUnavailabilityCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(DeleteUnavailabilityCommand request, CancellationToken cancellationToken)
    {
        var record = await _context.DoctorUnavailabilities
            .FirstOrDefaultAsync(u => u.Id == request.UnavailabilityId && u.DoctorId == request.DoctorId, cancellationToken);

        if (record is null)
            return Result<bool>.Failure(AppMessages.UnavailabilityNotFound, ErrorType.NotFound);

        var date = record.Date;
        _context.DoctorUnavailabilities.Remove(record);
        await _context.SaveChangesAsync(cancellationToken);
        await _cache.RemoveAsync(CacheKeys.AvailableSlots(request.DoctorId, date), cancellationToken);

        return Result<bool>.Success(true);
    }
}
