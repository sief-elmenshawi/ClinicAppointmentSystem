namespace Clinic.Application.Interfaces;

public interface IAppointmentReminderService
{
    Task SendUpcomingAppointmentRemindersAsync(CancellationToken cancellationToken = default);
}
