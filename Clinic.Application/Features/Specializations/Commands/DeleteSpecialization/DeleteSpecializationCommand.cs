using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Specializations.Commands.DeleteSpecialization;

public record DeleteSpecializationCommand(int Id) : IRequest<Result<bool>>;

public class DeleteSpecializationCommandHandler : IRequestHandler<DeleteSpecializationCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public DeleteSpecializationCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(DeleteSpecializationCommand request, CancellationToken cancellationToken)
    {
        var spec = await _context.Specializations
            .FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

        if (spec is null)
            return Result<bool>.Failure(AppMessages.SpecializationNotFound, ErrorType.NotFound);

        var hasDoctors = await _context.Doctors
            .AnyAsync(d => d.SpecializationId == request.Id, cancellationToken);

        if (hasDoctors)
            return Result<bool>.Failure(AppMessages.SpecializationHasDoctors, ErrorType.Conflict);

        _context.Specializations.Remove(spec);
        await _context.SaveChangesAsync(cancellationToken);

        await _cache.RemoveAsync(CacheKeys.ClinicsAll, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.SpecializationsPrefix, cancellationToken);

        return Result<bool>.Success(true);
    }
}
