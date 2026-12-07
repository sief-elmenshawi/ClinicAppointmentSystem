using System.Text;
using Npgsql;

namespace Clinic.Infrastructure.Persistence;

public static class ConnectionStringNormalizer
{
    public static bool IsPostgresProvider(string? configuredProvider, string? connectionString)
    {
        if (!string.IsNullOrWhiteSpace(configuredProvider))
        {
            if (configuredProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase)
                || configuredProvider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase)
                || configuredProvider.Equals("Npgsql", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (configuredProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        var trimmed = connectionString.Trim();
        return trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("Host=", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizePostgres(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var trimmed = connectionString.Trim();
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var uri = new Uri(trimmed);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/')
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var userInfoParts = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(userInfoParts[0]);
            if (userInfoParts.Length > 1)
            {
                builder.Password = Uri.UnescapeDataString(userInfoParts[1]);
            }
        }

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var pairs = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (var pair in pairs)
            {
                var kv = pair.Split('=', 2);
                var key = Uri.UnescapeDataString(kv[0]).ToLowerInvariant();
                var value = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : string.Empty;

                switch (key)
                {
                    case "sslmode":
                        if (Enum.TryParse<SslMode>(value, ignoreCase: true, out var sslMode))
                        {
                            builder.SslMode = sslMode;
                        }
                        break;
                    case "channel_binding":
                        if (Enum.TryParse<ChannelBinding>(value, ignoreCase: true, out var channelBinding))
                        {
                            builder.ChannelBinding = channelBinding;
                        }
                        break;
                    case "pooling":
                        if (bool.TryParse(value, out var pooling))
                        {
                            builder.Pooling = pooling;
                        }
                        break;
                }
            }
        }

        return builder.ConnectionString;
    }

    public static string NormalizeRedis(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var trimmed = connectionString.Trim();
        if (!trimmed.StartsWith("redis://", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var uri = new Uri(trimmed);
        var isTls = uri.Scheme.Equals("rediss", StringComparison.OrdinalIgnoreCase);
        var port = uri.Port > 0 ? uri.Port : 6379;

        var sb = new StringBuilder();
        sb.Append($"{uri.Host}:{port}");

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var userInfoParts = uri.UserInfo.Split(':', 2);
            if (userInfoParts.Length > 1)
            {
                var username = Uri.UnescapeDataString(userInfoParts[0]);
                var password = Uri.UnescapeDataString(userInfoParts[1]);
                if (!string.IsNullOrEmpty(username) && !username.Equals("default", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append($",user={username}");
                }
                if (!string.IsNullOrEmpty(password))
                {
                    sb.Append($",password={password}");
                }
            }
            else
            {
                var password = Uri.UnescapeDataString(userInfoParts[0]);
                if (!string.IsNullOrEmpty(password))
                {
                    sb.Append($",password={password}");
                }
            }
        }

        if (isTls)
        {
            sb.Append(",ssl=True");
        }

        sb.Append(",abortConnect=False");
        return sb.ToString();
    }
}
