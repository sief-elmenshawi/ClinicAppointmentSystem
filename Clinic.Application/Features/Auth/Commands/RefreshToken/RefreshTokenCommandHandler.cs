using Clinic.Application.Common;
using Clinic.Application.Features.Auth.Commands.Login;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;

namespace Clinic.Application.Features.Auth.Commands.RefreshToken;

public class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, Result<AuthResultDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IIdentityService _identityService;
    private readonly IClinicClock _clock;

    public RefreshTokenCommandHandler(
        IApplicationDbContext context,
        IJwtTokenGenerator jwtTokenGenerator,
        IIdentityService identityService,
        IClinicClock clock)
    {
        _context = context;
        _jwtTokenGenerator = jwtTokenGenerator;
        _identityService = identityService;
        _clock = clock;
    }

    public async Task<Result<AuthResultDto>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Result<AuthResultDto>.Failure(AppMessages.InvalidOrExpiredRefreshToken, ErrorType.Unauthorized);

        var tokenHash = RefreshTokenHasher.Hash(request.RefreshToken);
        var storedToken = await _context.RefreshTokens
            .FirstOrDefaultAsync(t => t.Token == tokenHash, cancellationToken);

        if (storedToken is null)
            return Result<AuthResultDto>.Failure(AppMessages.InvalidOrExpiredRefreshToken, ErrorType.Unauthorized);

        var now = _clock.UtcNow;

        // Reuse detection: if a revoked token is presented again, revoke all active tokens for this user.
        if (storedToken.IsRevoked)
        {
            await RevokeAllActiveTokensAsync(storedToken.UserId, now, cancellationToken);
            return Result<AuthResultDto>.Failure(AppMessages.InvalidOrExpiredRefreshToken, ErrorType.Unauthorized);
        }

        if (storedToken.ExpiresAt <= now)
            return Result<AuthResultDto>.Failure(AppMessages.InvalidOrExpiredRefreshToken, ErrorType.Unauthorized);

        // Extra hardening: if the paired access token is provided and belongs to another user, reject.
        if (!string.IsNullOrWhiteSpace(request.AccessToken))
        {
            var accessUserId = TryReadUserIdFromJwt(request.AccessToken);
            if (!string.IsNullOrWhiteSpace(accessUserId) && !string.Equals(accessUserId, storedToken.UserId, StringComparison.Ordinal))
                return Result<AuthResultDto>.Failure(AppMessages.InvalidOrExpiredRefreshToken, ErrorType.Unauthorized);
        }

        var email = await _identityService.GetUserEmailAsync(storedToken.UserId);
        if (string.IsNullOrWhiteSpace(email))
            return Result<AuthResultDto>.Failure(AppMessages.UserAccountNoLongerAvailable, ErrorType.Unauthorized);

        // Atomically claim and revoke the current refresh token on relational DBs to block concurrent replay.
        var isRelational = DbExceptionHelper.IsRelationalProvider(_context);
        if (isRelational)
        {
            var revokedCount = await _context.RefreshTokens
                .Where(t => t.Id == storedToken.Id && !t.IsRevoked)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true), cancellationToken);

            if (revokedCount == 0)
            {
                await RevokeAllActiveTokensAsync(storedToken.UserId, now, cancellationToken);
                return Result<AuthResultDto>.Failure(AppMessages.InvalidOrExpiredRefreshToken, ErrorType.Unauthorized);
            }
        }
        else
        {
            storedToken.IsRevoked = true;
        }

        var roles = await _identityService.GetRolesByUserIdAsync(storedToken.UserId);
        var newAccessToken = _jwtTokenGenerator.GenerateToken(storedToken.UserId, email, roles);
        var newRefreshToken = _jwtTokenGenerator.GenerateRefreshToken();

        _context.RefreshTokens.Add(new Domain.Entities.RefreshToken
        {
            Token = RefreshTokenHasher.Hash(newRefreshToken),
            UserId = storedToken.UserId,
            ExpiresAt = now.AddDays(7)
        });

        await _context.SaveChangesAsync(cancellationToken);

        return Result<AuthResultDto>.Success(new AuthResultDto(newAccessToken, newRefreshToken));
    }

    private async Task RevokeAllActiveTokensAsync(string userId, DateTime now, CancellationToken cancellationToken)
    {
        var activeTokens = await _context.RefreshTokens
            .Where(t => t.UserId == userId && !t.IsRevoked && t.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var t in activeTokens)
            t.IsRevoked = true;

        if (activeTokens.Count > 0)
            await _context.SaveChangesAsync(cancellationToken);
    }

    private static string? TryReadUserIdFromJwt(string accessToken)
    {
        try
        {
            var parts = accessToken.Split('.');
            if (parts.Length < 2) return null;
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2: payload += "=="; break;
                case 3: payload += "="; break;
            }
            var bytes = Convert.FromBase64String(payload);
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            foreach (var name in new[] { "sub", "nameid", ClaimTypes.NameIdentifier, "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier" })
            {
                if (root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
                    return prop.GetString();
            }
            return null;
        }
        catch
        {
            return null;
        }
    }
}
