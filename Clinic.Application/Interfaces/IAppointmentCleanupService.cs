namespace Clinic.Application.Interfaces;

public interface IAppointmentCleanupService
{
    Task CancelStalePendingAppointmentsAsync(CancellationToken cancellationToken = default);
}
