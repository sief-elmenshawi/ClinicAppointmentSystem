using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Clinics.Commands.UpdateClinic;

public record UpdateClinicCommand(int Id, string Name) : IRequest<Result<bool>>;

public class UpdateClinicCommandValidator : AbstractValidator<UpdateClinicCommand>
{
    public UpdateClinicCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().WithMessage(_ => AppMessages.ClinicNameRequired).MaximumLength(100);
    }
}

public class UpdateClinicCommandHandler : IRequestHandler<UpdateClinicCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public UpdateClinicCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(UpdateClinicCommand request, CancellationToken cancellationToken)
    {
        var clinic = await _context.Departments
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        if (clinic is null)
            return Result<bool>.Failure(AppMessages.DepartmentNotFound, ErrorType.NotFound);

        var name = request.Name.Trim();
        var normalized = name.ToLower();
        var duplicate = await _context.Departments
            .AnyAsync(d => d.Id != request.Id && d.Name.ToLower() == normalized, cancellationToken);

        if (duplicate)
            return Result<bool>.Failure(AppMessages.ClinicNameAlreadyExists, ErrorType.Conflict);

        clinic.Name = name;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            return Result<bool>.Failure(AppMessages.ClinicNameAlreadyExists, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.ClinicsAll, cancellationToken);
        return Result<bool>.Success(true);
    }
}
