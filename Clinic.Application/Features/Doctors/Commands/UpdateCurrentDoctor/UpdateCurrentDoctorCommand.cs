using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Doctors.Commands.UpdateCurrentDoctor;

public record UpdateCurrentDoctorCommand(string FullName, string? PhoneNumber) : IRequest<Result<bool>>;

public class UpdateCurrentDoctorCommandValidator : AbstractValidator<UpdateCurrentDoctorCommand>
{
    public UpdateCurrentDoctorCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.PhoneNumber).MaximumLength(20);
    }
}

public class UpdateCurrentDoctorCommandHandler : IRequestHandler<UpdateCurrentDoctorCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICacheService _cache;

    public UpdateCurrentDoctorCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _cache = cache;
    }

    public async Task<Result<bool>> Handle(UpdateCurrentDoctorCommand request, CancellationToken cancellationToken)
    {
        var userId = _currentUserService.UserId;
        if (string.IsNullOrEmpty(userId))
            return Result<bool>.Failure(AppMessages.Unauthorized, ErrorType.Unauthorized);

        var doctor = await _context.Doctors
            .FirstOrDefaultAsync(d => d.ApplicationUserId == userId, cancellationToken);

        if (doctor is null)
            return Result<bool>.Failure(AppMessages.NoDoctorProfileLinked, ErrorType.NotFound);

        doctor.FullName = request.FullName.Trim();
        doctor.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        await _context.SaveChangesAsync(cancellationToken);
        await _cache.RemoveByPrefixAsync(CacheKeys.DoctorsBySpecPrefix, cancellationToken);

        return Result<bool>.Success(true);
    }
}
