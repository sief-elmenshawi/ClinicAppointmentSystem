using Clinic.Application.Interfaces;
using Clinic.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Common;

public static class AppointmentSlotChecker
{
    public static async Task<Result<bool>> ValidateSlotAsync(
        IApplicationDbContext context,
        int doctorId,
        DateTime slotDateTime,
        int? excludeAppointmentId,
        bool isReschedule,
        CancellationToken cancellationToken)
    {
        var appointmentDate = DateOnly.FromDateTime(slotDateTime);
        var isUnavailable = await context.DoctorUnavailabilities
            .AsNoTracking()
            .AnyAsync(u => u.DoctorId == doctorId && u.Date == appointmentDate, cancellationToken);

        if (isUnavailable)
            return Result<bool>.Failure(AppMessages.DoctorUnavailableOnDate, ErrorType.Conflict);

        var dayOfWeek = slotDateTime.DayOfWeek;
        var timeOfDay = slotDateTime.TimeOfDay;
        var workingHour = await context.DoctorWorkingHours
            .AsNoTracking()
            .Where(w => w.DoctorId == doctorId && w.DayOfWeek == dayOfWeek)
            .FirstOrDefaultAsync(w => timeOfDay >= w.StartTime && timeOfDay < w.EndTime, cancellationToken);

        if (workingHour is null)
            return Result<bool>.Failure(AppMessages.OutsideWorkingHours);

        var slotDuration = TimeSpan.FromMinutes(workingHour.SlotDurationMinutes);
        if (timeOfDay + slotDuration > workingHour.EndTime)
            return Result<bool>.Failure(AppMessages.OutsideWorkingHours);

        if ((timeOfDay - workingHour.StartTime).Ticks % slotDuration.Ticks != 0)
            return Result<bool>.Failure(AppMessages.InvalidAppointmentSlot);

        var alreadyBooked = await context.Appointments
            .AsNoTracking()
            .AnyAsync(a => a.DoctorId == doctorId
                        && a.AppointmentDateTime == slotDateTime
                        && a.Status != AppointmentStatus.Cancelled
                        && (!excludeAppointmentId.HasValue || a.Id != excludeAppointmentId.Value),
                cancellationToken);

        if (alreadyBooked)
        {
            return Result<bool>.Failure(
                isReschedule ? AppMessages.NewSlotAlreadyBooked : AppMessages.SlotAlreadyBooked,
                ErrorType.Conflict);
        }

        return Result<bool>.Success(true);
    }
}
