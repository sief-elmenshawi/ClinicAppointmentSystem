using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Clinic.Infrastructure.Services;

public class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICacheService _cache;
    private readonly bool _requireConfirmedEmail;
    private readonly TimeSpan _stampCacheTtl;

    public IdentityService(
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        ICacheService cache,
        IOptions<JwtSettings> jwtSettings)
    {
        _userManager = userManager;
        _cache = cache;
        _requireConfirmedEmail = configuration.GetValue<bool>("AuthSettings:RequireConfirmedEmail");
        var minutes = Math.Max(jwtSettings.Value.ExpiryMinutes, 15);
        _stampCacheTtl = TimeSpan.FromMinutes(minutes + 5);
    }

    public async Task<(bool Succeeded, string? UserId, string? Error)> CreateUserAsync(
        string email, string password, string role)
    {
        var user = new ApplicationUser { UserName = email, Email = email };
        var result = await _userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            return (false, null, errors);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, role);
        if (!roleResult.Succeeded)
        {
            var errors = string.Join(", ", roleResult.Errors.Select(e => e.Description));
            await _userManager.DeleteAsync(user);
            return (false, null, errors);
        }

        return (true, user.Id, null);
    }

    public async Task<(bool Succeeded, string? UserId, IList<string>? Roles, string? Error)> ValidateCredentialsAsync(
        string email, string password)
    {
        var user = await _userManager.FindByEmailAsync(email);

        if (user is null)
            return (false, null, null, AppMessages.InvalidCredentials);

        if (await _userManager.IsLockedOutAsync(user))
            return (false, null, null, AppMessages.InvalidCredentials);

        var isPasswordValid = await _userManager.CheckPasswordAsync(user, password);

        if (!isPasswordValid)
        {
            await _userManager.AccessFailedAsync(user);
            return (false, null, null, AppMessages.InvalidCredentials);
        }

        if (_requireConfirmedEmail && !await _userManager.IsEmailConfirmedAsync(user))
            return (false, null, null, AppMessages.EmailNotConfirmed);

        await _userManager.ResetAccessFailedCountAsync(user);
        var roles = await _userManager.GetRolesAsync(user);

        return (true, user.Id, roles, null);
    }

    public async Task<string?> GetUserEmailAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        return user?.Email;
    }

    public async Task<string?> GetUserIdByEmailAsync(string email)
    {
        var user = await _userManager.FindByEmailAsync(email);
        return user?.Id;
    }

    public async Task<Dictionary<string, string?>> GetUserEmailsByIdsAsync(
        IEnumerable<string> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();

        if (ids.Count == 0)
            return new Dictionary<string, string?>();

        return await _userManager.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email, cancellationToken);
    }

    public async Task<IList<string>> GetRolesByUserIdAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        return user is null ? new List<string>() : await _userManager.GetRolesAsync(user);
    }

    public async Task<string?> GetSecurityStampAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        return user is null ? null : await _userManager.GetSecurityStampAsync(user);
    }

    public async Task DeleteUserAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is not null)
        {
            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Failed to delete identity user '{userId}': {errors}");
            }
        }
    }

    public async Task DeactivateUserAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return;

        await _userManager.SetLockoutEnabledAsync(user, true);
        var lockResult = await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        if (!lockResult.Succeeded)
        {
            var errors = string.Join(", ", lockResult.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Failed to deactivate identity user '{userId}': {errors}");
        }

        await RotateAndPublishSecurityStampAsync(user);
    }

    public async Task ReactivateUserAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return;

        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        await RotateAndPublishSecurityStampAsync(user);
    }

    public async Task<(bool Succeeded, string? Error)> ChangePasswordAsync(
        string userId, string currentPassword, string newPassword)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return (false, AppMessages.UserAccountNoLongerAvailable);

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(e => e.Description));
            return (false, errors);
        }

        await RotateAndPublishSecurityStampAsync(user);
        return (true, null);
    }

    public async Task<string?> GenerateEmailConfirmationTokenAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        return user is null ? null : await _userManager.GenerateEmailConfirmationTokenAsync(user);
    }

    public async Task<(bool Succeeded, string? Error)> ConfirmEmailAsync(string userId, string token)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return (false, AppMessages.UserAccountNoLongerAvailable);

        var result = await _userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded
            ? (true, null)
            : (false, string.Join(", ", result.Errors.Select(e => e.Description)));
    }

    public async Task<string?> GeneratePasswordResetTokenAsync(string email)
    {
        var user = await _userManager.FindByEmailAsync(email);
        return user is null ? null : await _userManager.GeneratePasswordResetTokenAsync(user);
    }

    public async Task<(bool Succeeded, string? Error)> ResetPasswordAsync(
        string email, string token, string newPassword)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
            return (false, AppMessages.InvalidCredentials);

        var result = await _userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
            return (false, string.Join(", ", result.Errors.Select(e => e.Description)));

        await RotateAndPublishSecurityStampAsync(user);
        return (true, null);
    }

    private async Task RotateAndPublishSecurityStampAsync(ApplicationUser user)
    {
        await _userManager.UpdateSecurityStampAsync(user);
        var updatedStamp = await _userManager.GetSecurityStampAsync(user);
        if (!string.IsNullOrWhiteSpace(updatedStamp))
        {
            await _cache.SetAsync(CacheKeys.UserSecurityStamp(user.Id), updatedStamp, _stampCacheTtl);
        }
    }
}
