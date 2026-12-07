using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.UpdateDoctor;

public record UpdateDoctorCommand : IRequest<Result<bool>>
{
    public int DoctorId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public int SpecializationId { get; init; }
    public decimal ConsultationFee { get; init; }
    public string? PhoneNumber { get; init; }
}

public class UpdateDoctorCommandValidator : AbstractValidator<UpdateDoctorCommand>
{
    public UpdateDoctorCommandValidator()
    {
        RuleFor(x => x.DoctorId).GreaterThan(0);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.SpecializationId).GreaterThan(0);
        RuleFor(x => x.ConsultationFee).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PhoneNumber).MaximumLength(20);
    }
}

public class UpdateDoctorCommandHandler : IRequestHandler<UpdateDoctorCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;

    public UpdateDoctorCommandHandler(IApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(UpdateDoctorCommand request, CancellationToken cancellationToken)
    {
        var doctor = await _context.Doctors
            .FirstOrDefaultAsync(d => d.Id == request.DoctorId, cancellationToken);

        if (doctor is null)
            return Result<bool>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var specExists = await _context.Specializations
            .AnyAsync(s => s.Id == request.SpecializationId, cancellationToken);

        if (!specExists)
            return Result<bool>.Failure(AppMessages.SpecializationNotFound, ErrorType.NotFound);

        doctor.FullName = request.FullName.Trim();
        doctor.SpecializationId = request.SpecializationId;
        doctor.ConsultationFee = request.ConsultationFee;
        doctor.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        await _context.SaveChangesAsync(cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);

        return Result<bool>.Success(true);
    }
}
