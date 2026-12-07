using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Clinic.Application.Features.Appointments.Commands.CreateAppointment;

public class CreateAppointmentCommandHandler : IRequestHandler<CreateAppointmentCommand, Result<int>>
{
    private readonly IApplicationDbContext _context;
    private readonly IIdentityService _identityService;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<CreateAppointmentCommandHandler> _logger;
    private readonly ICacheService _cache;

    public CreateAppointmentCommandHandler(
        IApplicationDbContext context,
        IIdentityService identityService,
        ICurrentUserService currentUserService,
        ILogger<CreateAppointmentCommandHandler> logger,
        ICacheService cache)
    {
        _context = context;
        _identityService = identityService;
        _currentUserService = currentUserService;
        _logger = logger;
        _cache = cache;
    }

    public async Task<Result<int>> Handle(CreateAppointmentCommand request, CancellationToken cancellationToken)
    {
        var doctorExists = await _context.Doctors
            .AnyAsync(d => d.Id == request.DoctorId, cancellationToken);
        if (!doctorExists)
            return Result<int>.Failure(AppMessages.DoctorNotFound, ErrorType.NotFound);

        var patient = await _context.Patients
            .FirstOrDefaultAsync(p => p.Id == request.PatientId, cancellationToken);
        if (patient is null)
            return Result<int>.Failure(AppMessages.PatientNotFound, ErrorType.NotFound);

        var isAdmin = _currentUserService.IsInRole("Admin");
        var isOwner = patient.ApplicationUserId == _currentUserService.UserId;
        if (!isAdmin && !isOwner)
            return Result<int>.Failure(AppMessages.NotAuthorizedToBookForPatient, ErrorType.Forbidden);

        var slotCheck = await AppointmentSlotChecker.ValidateSlotAsync(
            _context, request.DoctorId, request.AppointmentDateTime,
            excludeAppointmentId: null, isReschedule: false, cancellationToken);
        if (!slotCheck.IsSuccess)
            return Result<int>.Failure(slotCheck.Error!, slotCheck.ErrorType);

        var appointment = new Appointment
        {
            DoctorId = request.DoctorId,
            PatientId = request.PatientId,
            AppointmentDateTime = request.AppointmentDateTime,
            Status = AppointmentStatus.Pending
        };
        _context.Appointments.Add(appointment);

        var email = await _identityService.GetUserEmailAsync(patient.ApplicationUserId);

        try
        {
            var isRelational = DbExceptionHelper.IsRelationalProvider(_context);
            if (isRelational)
            {
                var dbContext = (DbContext)_context;
                await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
                await _context.SaveChangesAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(email))
                {
                    _context.OutboxMessages.Add(new OutboxMessage
                    {
                        Type = OutboxMessageTypes.AppointmentCreated,
                        Payload = JsonSerializer.Serialize(new AppointmentCreatedOutbox(
                            appointment.Id, request.DoctorId, patient.FullName, email, appointment.AppointmentDateTime))
                    });
                    await _context.SaveChangesAsync(cancellationToken);
                }

                await tx.CommitAsync(cancellationToken);
            }
            else
            {
                await _context.SaveChangesAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(email))
                {
                    _context.OutboxMessages.Add(new OutboxMessage
                    {
                        Type = OutboxMessageTypes.AppointmentCreated,
                        Payload = JsonSerializer.Serialize(new AppointmentCreatedOutbox(
                            appointment.Id, request.DoctorId, patient.FullName, email, appointment.AppointmentDateTime))
                    });
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }
        }
        catch (DbUpdateException ex) when (DbExceptionHelper.IsUniqueConstraintViolation(ex))
        {
            return Result<int>.Failure(AppMessages.SlotJustBooked, ErrorType.Conflict);
        }

        var appointmentDate = DateOnly.FromDateTime(request.AppointmentDateTime);
        await _cache.RemoveAsync(CacheKeys.AvailableSlots(request.DoctorId, appointmentDate), cancellationToken);
        ClinicMetrics.AppointmentsBooked.Add(1);
        return Result<int>.Success(appointment.Id);
    }
}
