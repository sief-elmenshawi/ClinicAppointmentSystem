using System.Security.Cryptography;
using System.Text;
using Hangfire.Dashboard;

namespace Clinic.API;

// Restrict Hangfire dashboard to authenticated Admin users or configured Basic Auth credentials.
public sealed class HangfireAdminAuthFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        if (httpContext.User.Identity?.IsAuthenticated == true
            && httpContext.User.IsInRole("Admin"))
        {
            return true;
        }

        var config = httpContext.RequestServices.GetService<IConfiguration>();
        var configuredUser = config?["Hangfire:DashboardUser"];
        var configuredPass = config?["Hangfire:DashboardPassword"];
        if (string.IsNullOrWhiteSpace(configuredUser) || string.IsNullOrWhiteSpace(configuredPass))
            return false;

        var authHeader = httpContext.Request.Headers.Authorization.ToString();
        if (!authHeader.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"Hangfire Dashboard\"";
            return false;
        }

        try
        {
            var encoded = authHeader["Basic ".Length..].Trim();
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            var sep = decoded.IndexOf(':');
            if (sep <= 0) return false;

            var user = decoded[..sep];
            var pass = decoded[(sep + 1)..];

            if (FixedTimeEquals(user, configuredUser) && FixedTimeEquals(pass, configuredPass))
                return true;
        }
        catch
        {
            // Ignore malformed header.
        }

        httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"Hangfire Dashboard\"";
        return false;
    }

    private static bool FixedTimeEquals(string a, string b)
    {
        var aBytes = Encoding.UTF8.GetBytes(a);
        var bBytes = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }
}
