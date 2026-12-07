using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Patients.Commands.UpdateCurrentPatient;

public record UpdateCurrentPatientCommand(
    string FullName,
    DateTime DateOfBirth,
    string? MedicalHistory) : IRequest<Result<bool>>;

public class UpdateCurrentPatientCommandValidator : AbstractValidator<UpdateCurrentPatientCommand>
{
    public UpdateCurrentPatientCommandValidator(IClinicClock clock)
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob < clock.UtcNow)
            .WithMessage(_ => AppMessages.DateOfBirthMustBePast);
        RuleFor(x => x.MedicalHistory).MaximumLength(2000);
    }
}

public class UpdateCurrentPatientCommandHandler : IRequestHandler<UpdateCurrentPatientCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    public UpdateCurrentPatientCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<Result<bool>> Handle(UpdateCurrentPatientCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(userId))
            return Result<bool>.Failure(AppMessages.Unauthorized, ErrorType.Unauthorized);

        var patient = await _context.Patients
            .FirstOrDefaultAsync(p => p.ApplicationUserId == userId, cancellationToken);

        if (patient is null)
            return Result<bool>.Failure(AppMessages.NoPatientProfileLinked, ErrorType.NotFound);

        patient.FullName = request.FullName.Trim();
        patient.DateOfBirth = request.DateOfBirth;
        patient.MedicalHistory = request.MedicalHistory;

        await _context.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}
