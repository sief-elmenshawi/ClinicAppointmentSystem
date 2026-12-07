namespace Clinic.Application.Interfaces;

public interface IClinicClock
{
    DateTime UtcNow { get; }
    DateTime Now { get; }
    DateOnly Today { get; }
}
