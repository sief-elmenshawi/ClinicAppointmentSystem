namespace Clinic.Application.Interfaces;

public interface IIdentityService
{
    Task<(bool Succeeded, string? UserId, string? Error)> CreateUserAsync(
        string email, string password, string role);

    Task<(bool Succeeded, string? UserId, IList<string>? Roles, string? Error)> ValidateCredentialsAsync(
        string email, string password);

    Task<string?> GetUserEmailAsync(string userId);
    Task<string?> GetUserIdByEmailAsync(string email);
    Task<Dictionary<string, string?>> GetUserEmailsByIdsAsync(
        IEnumerable<string> userIds, CancellationToken cancellationToken = default);
    Task<IList<string>> GetRolesByUserIdAsync(string userId);
    Task DeleteUserAsync(string userId);
    Task DeactivateUserAsync(string userId);
    Task ReactivateUserAsync(string userId);
    Task<string?> GetSecurityStampAsync(string userId);
    Task<(bool Succeeded, string? Error)> ChangePasswordAsync(
        string userId, string currentPassword, string newPassword);

    Task<string?> GenerateEmailConfirmationTokenAsync(string userId);
    Task<(bool Succeeded, string? Error)> ConfirmEmailAsync(string userId, string token);
    Task<string?> GeneratePasswordResetTokenAsync(string email);
    Task<(bool Succeeded, string? Error)> ResetPasswordAsync(
        string email, string token, string newPassword);
}
