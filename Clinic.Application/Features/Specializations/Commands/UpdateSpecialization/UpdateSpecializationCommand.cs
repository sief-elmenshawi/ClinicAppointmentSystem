using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Specializations.Commands.UpdateSpecialization;

public record UpdateSpecializationCommand(int Id, string Name, int DepartmentId) : IRequest<Result<bool>>;

public class UpdateSpecializationCommandValidator : AbstractValidator<UpdateSpecializationCommand>
{
    public UpdateSpecializationCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().WithMessage(_ => AppMessages.SpecializationNameRequired).MaximumLength(100);
        RuleFor(x => x.DepartmentId).GreaterThan(0);
    }
}

public class UpdateSpecializationCommandHandler : IRequestHandler<UpdateSpecializationCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public UpdateSpecializationCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(UpdateSpecializationCommand request, CancellationToken cancellationToken)
    {
        var spec = await _context.Specializations
            .FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

        if (spec is null)
            return Result<bool>.Failure(AppMessages.SpecializationNotFound, ErrorType.NotFound);

        var deptExists = await _context.Departments
            .AnyAsync(d => d.Id == request.DepartmentId, cancellationToken);

        if (!deptExists)
            return Result<bool>.Failure(AppMessages.DepartmentNotFound, ErrorType.NotFound);

        var name = request.Name.Trim();
        var normalized = name.ToLower();
        var duplicate = await _context.Specializations
            .AnyAsync(s => s.Id != request.Id && s.Name.ToLower() == normalized, cancellationToken);

        if (duplicate)
            return Result<bool>.Failure(AppMessages.SpecializationAlreadyExists, ErrorType.Conflict);

        spec.Name = name;
        spec.DepartmentId = request.DepartmentId;

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            return Result<bool>.Failure(AppMessages.SpecializationAlreadyExists, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.ClinicsAll, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.SpecializationsPrefix, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);

        return Result<bool>.Success(true);
    }
}
