namespace Clinic.Application.Interfaces;

public interface IRealtimeNotifier
{
    Task NotifyUserAsync(string userId, string eventName, object payload, CancellationToken cancellationToken = default);
}
