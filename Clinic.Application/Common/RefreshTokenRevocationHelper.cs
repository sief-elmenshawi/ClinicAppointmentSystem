using Clinic.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Common;

public static class RefreshTokenRevocationHelper
{
    public static async Task<int> RevokeAllActiveForUserAsync(
        IApplicationDbContext context,
        string userId,
        DateTime utcNow,
        bool saveChanges,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return 0;

        var activeTokens = await context.RefreshTokens
            .Where(t => t.UserId == userId && !t.IsRevoked && t.ExpiresAt > utcNow)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
            token.IsRevoked = true;

        if (saveChanges && activeTokens.Count > 0)
            await context.SaveChangesAsync(cancellationToken);

        return activeTokens.Count;
    }
}
