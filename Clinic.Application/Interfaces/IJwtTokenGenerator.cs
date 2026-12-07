namespace Clinic.Application.Interfaces;

public interface IJwtTokenGenerator
{
    string GenerateToken(string userId, string email, IList<string> roles, string? securityStamp = null);
    string GenerateRefreshToken();
}
