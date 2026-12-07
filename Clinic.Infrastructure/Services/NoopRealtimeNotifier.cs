using Clinic.Application.Interfaces;

namespace Clinic.Infrastructure.Services;

public sealed class NoopRealtimeNotifier : IRealtimeNotifier
{
    public Task NotifyUserAsync(
        string userId, string eventName, object payload, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
