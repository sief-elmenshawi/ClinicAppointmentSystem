using Clinic.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Clinic.Infrastructure.Services;

public sealed class ClinicClock : IClinicClock
{
    private readonly TimeZoneInfo _clinicTimeZone;

    public ClinicClock(IConfiguration configuration)
    {
        var tzId = configuration["Clinic:TimeZoneId"];
        _clinicTimeZone = !string.IsNullOrWhiteSpace(tzId)
            ? TimeZoneInfo.FindSystemTimeZoneById(tzId)
            : TimeZoneInfo.Local;
    }

    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _clinicTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(Now);
}
