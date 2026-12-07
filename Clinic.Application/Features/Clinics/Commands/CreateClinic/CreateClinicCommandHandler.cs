using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Clinics.Commands.CreateClinic;

public class CreateClinicCommandHandler : IRequestHandler<CreateClinicCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public CreateClinicCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<int>> Handle(CreateClinicCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var normalizedClinicName = name.ToLower();
        var exists = await _context.Departments
            .AnyAsync(d => d.Name.ToLower() == normalizedClinicName, cancellationToken);
        if (exists)
            return Result<int>.Failure(AppMessages.ClinicNameAlreadyExists, ErrorType.Conflict);

        var specializationNames = (request.SpecializationNames ?? new List<string>())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (specializationNames.Count > 0)
        {
            var normalizedSpecs = specializationNames.Select(s => s.ToLower()).ToList();
            var anyExistingSpec = await _context.Specializations
                .AnyAsync(s => normalizedSpecs.Contains(s.Name.ToLower()), cancellationToken);

            if (anyExistingSpec)
                return Result<int>.Failure(AppMessages.SpecializationAlreadyExists, ErrorType.Conflict);
        }

        var department = new Department
        {
            Name = name,
            Specializations = specializationNames
                .Select(s => new Specialization { Name = s })
                .ToList()
        };

        _context.Departments.Add(department);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            // Could be clinic name or specialization name race.
            var clinicRace = await _context.Departments
                .AnyAsync(d => d.Name.ToLower() == normalizedClinicName, cancellationToken);
            return Result<int>.Failure(
                clinicRace ? AppMessages.ClinicNameAlreadyExists : AppMessages.SpecializationAlreadyExists,
                ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.ClinicsAll, cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.SpecializationsPrefix, cancellationToken);

        return Result<int>.Success(department.Id);
    }
}
