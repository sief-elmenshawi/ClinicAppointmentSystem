using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.DeleteWorkingHour;

public record DeleteWorkingHourCommand(int DoctorId, int WorkingHourId) : IRequest<Result<bool>>;

public class DeleteWorkingHourCommandHandler : IRequestHandler<DeleteWorkingHourCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public DeleteWorkingHourCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(DeleteWorkingHourCommand request, CancellationToken cancellationToken)
    {
        var workingHour = await _context.DoctorWorkingHours
            .FirstOrDefaultAsync(w => w.Id == request.WorkingHourId && w.DoctorId == request.DoctorId, cancellationToken);

        if (workingHour is null)
            return Result<bool>.Failure(AppMessages.WorkingHourNotFound, ErrorType.NotFound);

        _context.DoctorWorkingHours.Remove(workingHour);
        await _context.SaveChangesAsync(cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.AvailableSlotsPrefix + request.DoctorId + ":", cancellationToken);

        return Result<bool>.Success(true);
    }
}
