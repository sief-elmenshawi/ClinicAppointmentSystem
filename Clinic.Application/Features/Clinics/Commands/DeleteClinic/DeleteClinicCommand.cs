using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Clinics.Commands.DeleteClinic;

public record DeleteClinicCommand(int Id) : IRequest<Result<bool>>;

public class DeleteClinicCommandHandler : IRequestHandler<DeleteClinicCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public DeleteClinicCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(DeleteClinicCommand request, CancellationToken cancellationToken)
    {
        var clinic = await _context.Departments
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        if (clinic is null)
            return Result<bool>.Failure(AppMessages.DepartmentNotFound, ErrorType.NotFound);

        var hasSpecs = await _context.Specializations
            .AnyAsync(s => s.DepartmentId == request.Id, cancellationToken);

        if (hasSpecs)
            return Result<bool>.Failure(AppMessages.ClinicHasSpecializations, ErrorType.Conflict);

        _context.Departments.Remove(clinic);
        await _context.SaveChangesAsync(cancellationToken);
        await _cache.RemoveAsync(CacheKeys.ClinicsAll, cancellationToken);

        return Result<bool>.Success(true);
    }
}
