using Clinic.API.Hubs;
using Clinic.Application.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace Clinic.API.Services;

public sealed class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<NotificationsHub> _hubContext;
    private readonly ILogger<SignalRRealtimeNotifier> _logger;

    public SignalRRealtimeNotifier(
        IHubContext<NotificationsHub> hubContext,
        ILogger<SignalRRealtimeNotifier> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task NotifyUserAsync(
        string userId, string eventName, object payload, CancellationToken cancellationToken = default)
    {
        try
        {
            await _hubContext.Clients
                .Group($"user:{userId}")
                .SendAsync(eventName, payload, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR notification delivery failed for user {UserId}", userId);
        }
    }
}
