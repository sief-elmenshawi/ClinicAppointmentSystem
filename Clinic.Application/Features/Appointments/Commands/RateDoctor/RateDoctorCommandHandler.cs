using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Appointments.Commands.RateDoctor;

public class RateDoctorCommandHandler : IRequestHandler<RateDoctorCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICacheService _cache;

    public RateDoctorCommandHandler(IApplicationDbContext context, ICurrentUserService currentUserService, ICacheService cache)
    {
        _context = context;
        _currentUserService = currentUserService;
        _cache = cache;
    }

    public async Task<Result<int>> Handle(RateDoctorCommand request, CancellationToken cancellationToken)
    {
        var appointment = await _context.Appointments
            .Include(a => a.Patient)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId, cancellationToken);

        if (appointment is null)
            return Result<int>.Failure(AppMessages.AppointmentNotFound, ErrorType.NotFound);

        if (appointment.Patient.ApplicationUserId != _currentUserService.UserId)
            return Result<int>.Failure(AppMessages.NotAuthorizedToRateAppointment, ErrorType.Forbidden);

        if (appointment.Status != AppointmentStatus.Completed)
            return Result<int>.Failure(AppMessages.CanOnlyRateCompleted, ErrorType.Conflict);

        var alreadyRated = await _context.DoctorRatings
            .AnyAsync(r => r.AppointmentId == request.AppointmentId, cancellationToken);

        if (alreadyRated)
            return Result<int>.Failure(AppMessages.AlreadyRated, ErrorType.Conflict);

        var rating = new DoctorRating
        {
            AppointmentId = appointment.Id,
            DoctorId = appointment.DoctorId,
            PatientId = appointment.PatientId,
            Score = request.Score,
            Comment = request.Comment
        };

        _context.DoctorRatings.Add(rating);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            return Result<int>.Failure(AppMessages.AppointmentAlreadyRated, ErrorType.Conflict);
        }

        await _cache.RemoveAsync(CacheKeys.DoctorRatings(appointment.DoctorId), cancellationToken);
        return Result<int>.Success(rating.Id);
    }
}
