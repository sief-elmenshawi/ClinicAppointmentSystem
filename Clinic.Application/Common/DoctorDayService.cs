using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Common;

public class DoctorDayService
{
    private readonly IApplicationDbContext _context;

    public DoctorDayService(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<DoctorDayStatusDto>> ComputeAsync(
        List<Doctor> doctors, DateOnly date, CancellationToken cancellationToken)
    {
        if (doctors.Count == 0)
            return new List<DoctorDayStatusDto>();

        var doctorIds = doctors.Select(d => d.Id).ToList();
        var dayOfWeek = date.DayOfWeek;

        var absentIds = (await _context.DoctorUnavailabilities
            .AsNoTracking()
            .Where(u => doctorIds.Contains(u.DoctorId) && u.Date == date)
            .Select(u => u.DoctorId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var hours = await _context.DoctorWorkingHours
            .AsNoTracking()
            .Where(w => doctorIds.Contains(w.DoctorId) && w.DayOfWeek == dayOfWeek)
            .ToListAsync(cancellationToken);

        var hoursByDoctor = hours
            .GroupBy(h => h.DoctorId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);

        var bookedTimesByDoctor = (await _context.Appointments
            .AsNoTracking()
            .Where(a => doctorIds.Contains(a.DoctorId)
                        && a.AppointmentDateTime >= dayStart
                        && a.AppointmentDateTime < dayEnd
                        && a.Status != AppointmentStatus.Cancelled)
            .Select(a => new { a.DoctorId, a.AppointmentDateTime })
            .ToListAsync(cancellationToken))
            .GroupBy(a => a.DoctorId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.AppointmentDateTime).ToHashSet());

        var result = new List<DoctorDayStatusDto>();

        foreach (var doctor in doctors)
        {
            var specName = doctor.Specialization?.Name ?? string.Empty;

            if (absentIds.Contains(doctor.Id))
            {
                result.Add(new DoctorDayStatusDto(
                    doctor.Id, doctor.FullName, specName, doctor.ConsultationFee,
                    null, null, 0, 0, 0, "Absent"));
                continue;
            }

            if (!hoursByDoctor.TryGetValue(doctor.Id, out var workingHours) || workingHours.Count == 0)
            {
                result.Add(new DoctorDayStatusDto(
                    doctor.Id, doctor.FullName, specName, doctor.ConsultationFee,
                    null, null, 0, 0, 0, "Off"));
                continue;
            }

            var start = workingHours.Min(w => w.StartTime);
            var end = workingHours.Max(w => w.EndTime);
            var durationMinutes = workingHours.Min(w => w.SlotDurationMinutes);

            var bookedTimes = bookedTimesByDoctor.TryGetValue(doctor.Id, out var set)
                ? set
                : new HashSet<DateTime>();

            var totalSlots = 0;
            var availableCount = 0;
            foreach (var wh in workingHours)
            {
                var slotStart = date.ToDateTime(TimeOnly.FromTimeSpan(wh.StartTime));
                var shiftEnd = date.ToDateTime(TimeOnly.FromTimeSpan(wh.EndTime));

                while (slotStart.AddMinutes(wh.SlotDurationMinutes) <= shiftEnd)
                {
                    totalSlots++;
                    if (!bookedTimes.Contains(slotStart))
                        availableCount++;
                    slotStart = slotStart.AddMinutes(wh.SlotDurationMinutes);
                }
            }

            var bookedCount = bookedTimes.Count;
            var status = bookedCount > 0 ? "Working" : "Free";

            result.Add(new DoctorDayStatusDto(
                doctor.Id, doctor.FullName, specName, doctor.ConsultationFee,
                start, end, durationMinutes, bookedCount, availableCount, status));
        }

        return result;
    }
}
