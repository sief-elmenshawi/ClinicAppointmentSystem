using Clinic.Application.Interfaces;
using Clinic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Clinic.Infrastructure.Services;

public class RefreshTokenCleanupService : IRefreshTokenCleanupService
{
    private readonly ApplicationDbContext _context;
    private readonly IClinicClock _clock;
    private readonly ILogger<RefreshTokenCleanupService> _logger;

    public RefreshTokenCleanupService(
        ApplicationDbContext context,
        IClinicClock clock,
        ILogger<RefreshTokenCleanupService> logger)
    {
        _context = context;
        _clock = clock;
        _logger = logger;
    }

    public async Task CleanupExpiredTokensAsync(CancellationToken cancellationToken = default)
    {
        // Keep revoked tokens until their natural ExpiresAt so reuse detection remains effective.
        var now = _clock.UtcNow;

        var deleted = await _context.RefreshTokens
            .Where(t => t.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted > 0)
            _logger.LogInformation("Cleaned up {Count} expired refresh tokens", deleted);
    }
}
