using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Specializations.Commands.CreateSpecialization;

public class CreateSpecializationCommandHandler
    : IRequestHandler<CreateSpecializationCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public CreateSpecializationCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<int>> Handle(
        CreateSpecializationCommand request, CancellationToken cancellationToken)
    {
        var departmentExists = await _context.Departments
            .AnyAsync(d => d.Id == request.DepartmentId, cancellationToken);

        if (!departmentExists)
            return Result<int>.Failure(AppMessages.DepartmentNotFound, ErrorType.NotFound);

        var name = request.Name.Trim();
        var normalized = name.ToLower();
        var exists = await _context.Specializations
            .AnyAsync(s => s.Name.ToLower() == normalized, cancellationToken);

        if (exists)
            return Result<int>.Failure(AppMessages.SpecializationAlreadyExists, ErrorType.Conflict);

        var specialization = new Specialization
        {
            Name = name,
            DepartmentId = request.DepartmentId
        };

        _context.Specializations.Add(specialization);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            return Result<int>.Failure(AppMessages.SpecializationAlreadyExists, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.ClinicsAll, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.SpecializationsPrefix, cancellationToken);

        return Result<int>.Success(specialization.Id);
    }
}
