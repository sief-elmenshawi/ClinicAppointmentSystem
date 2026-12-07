using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Infrastructure.Identity;
using Clinic.Infrastructure.Persistence;
using Clinic.Infrastructure.Services;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;
using System.Text;

namespace Clinic.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        var useInMemory = configuration.GetValue<bool>("UseInMemoryDatabase");
        var disableHangfire = configuration.GetValue<bool>("DisableHangfire");
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration["DATABASE_URL"];
        var isPostgres = !useInMemory && ConnectionStringNormalizer.IsPostgresProvider(
            configuration["Database:Provider"],
            connectionString);

        if (useInMemory)
        {
            var dbName = configuration["InMemoryDatabaseName"] ?? "ClinicTestDb";
            services.AddDbContextPool<ApplicationDbContext>(options => options.UseInMemoryDatabase(dbName));
        }
        else if (isPostgres)
        {
            var normalizedConn = ConnectionStringNormalizer.NormalizePostgres(
                connectionString ?? throw new InvalidOperationException("Postgres connection string is missing."));
            services.AddDbContextPool<PostgresApplicationDbContext>(options =>
                options.UseNpgsql(normalizedConn));
            services.AddScoped<ApplicationDbContext>(provider =>
                provider.GetRequiredService<PostgresApplicationDbContext>());
        }
        else
        {
            services.AddDbContextPool<ApplicationDbContext>(options =>
                options.UseSqlServer(connectionString));
        }

        services.AddScoped<IApplicationDbContext>(provider =>
            provider.GetRequiredService<ApplicationDbContext>());

        services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequiredLength = 6;
            options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;
        })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton<IClinicClock, ClinicClock>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();

        // Caching (Redis if configured, otherwise in-memory for local/dev)
        var rawRedisConnection = configuration.GetConnectionString("Redis") ?? configuration["Redis:Configuration"];
        var redisConnection = !string.IsNullOrWhiteSpace(rawRedisConnection)
            ? ConnectionStringNormalizer.NormalizeRedis(rawRedisConnection)
            : null;
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = configuration["Redis:InstanceName"] ?? "clinic:";
            });
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnection));
        }
        else
        {
            services.AddDistributedMemoryCache();
        }
        services.AddSingleton<ICacheService, CacheService>();

        // JWT Settings binding
        var jwtSettings = configuration.GetSection("JwtSettings").Get<JwtSettings>()
            ?? throw new InvalidOperationException("JwtSettings section is missing.");
        services.Configure<JwtSettings>(configuration.GetSection("JwtSettings"));

        ValidateJwtSecret(jwtSettings.Secret, IsDevelopment(configuration));

        // JWT Authentication
        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidAudience = jwtSettings.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret))
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/notifications"))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var userId = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                        if (string.IsNullOrWhiteSpace(userId))
                            return;

                        var cache = context.HttpContext.RequestServices.GetRequiredService<ICacheService>();
                        var cachedStamp = await cache.GetAsync<string>(
                            CacheKeys.UserSecurityStamp(userId), context.HttpContext.RequestAborted);

                        if (cachedStamp is not null)
                        {
                            var tokenStamp = context.Principal?.FindFirst("sstamp")?.Value;
                            if (!string.Equals(cachedStamp, tokenStamp, StringComparison.Ordinal))
                                context.Fail("Token has been revoked.");
                        }
                    }
                };
            });

        if (!disableHangfire && !useInMemory)
        {
            services.AddHangfire(config =>
            {
                config
                    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                    .UseSimpleAssemblyNameTypeSerializer()
                    .UseRecommendedSerializerSettings();

                if (isPostgres)
                {
                    var normalizedConn = ConnectionStringNormalizer.NormalizePostgres(connectionString!);
                    config.UsePostgreSqlStorage(options => options.UseNpgsqlConnection(normalizedConn));
                }
                else
                {
                    config.UseSqlServerStorage(connectionString);
                }
            });

            services.AddHangfireServer();
        }
        else
        {
            // Keep Hangfire types resolvable in testing/in-memory scenarios.
            services.AddSingleton<IRecurringJobManager>(_ => new NoopRecurringJobManager());
        }

        services.AddOptions<EmailSettings>()
            .Bind(configuration.GetSection("EmailSettings"))
            .Validate(s => !s.Enabled || (!string.IsNullOrWhiteSpace(s.Host) && s.Port > 0 && !string.IsNullOrWhiteSpace(s.FromAddress)),
                "EmailSettings:Host, Port (> 0), and FromAddress are required when EmailSettings:Enabled is true.")
            .ValidateOnStart();

        services.AddOptions<SmsSettings>()
            .Bind(configuration.GetSection("SmsSettings"))
            .Validate(s => !s.Enabled || Uri.TryCreate(s.WebhookUrl, UriKind.Absolute, out _),
                "SmsSettings:WebhookUrl must be a valid absolute URI when SmsSettings:Enabled is true.")
            .ValidateOnStart();

        services.AddScoped<IAppointmentCleanupService, AppointmentCleanupService>();
        services.AddScoped<IAppointmentReminderService, AppointmentReminderService>();
        services.AddScoped<IRefreshTokenCleanupService, RefreshTokenCleanupService>();
        services.AddScoped<IOutboxProcessor, OutboxProcessor>();
        services.AddSingleton<IRealtimeNotifier, NoopRealtimeNotifier>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddHttpClient<ISmsSender, SmsSender>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        var health = services.AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>(name: "database", tags: new[] { "ready" });

        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            health.AddRedis(redisConnection, name: "redis", tags: new[] { "ready" });
        }

        return services;
    }

    private static void ValidateJwtSecret(string? secret, bool isDevelopment)
    {
        var isKnownPlaceholder = string.IsNullOrWhiteSpace(secret)
                                 || string.Equals(secret, "CHANGE_ME_IN_PRODUCTION", StringComparison.Ordinal)
                                 || secret!.Length < 32;

        // Reject committed dev secret outside Development.
        if (!isDevelopment && secret?.Contains("DevOnly", StringComparison.OrdinalIgnoreCase) == true)
            isKnownPlaceholder = true;

        if (isKnownPlaceholder)
        {
            throw new InvalidOperationException(
                "JwtSettings:Secret must be at least 32 characters and must not be a committed placeholder. " +
                "Set it via environment variable JwtSettings__Secret (or user-secrets in development).");
        }
    }

    private static bool IsDevelopment(IConfiguration configuration)
    {
        var environment = configuration["ASPNETCORE_ENVIRONMENT"]
                          ?? configuration["DOTNET_ENVIRONMENT"]
                          ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                          ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        return string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed class NoopRecurringJobManager : IRecurringJobManager
{
    public void AddOrUpdate(string recurringJobId, Hangfire.Common.Job job, string cronExpression, RecurringJobOptions options) { }
    public void Trigger(string recurringJobId) { }
    public void RemoveIfExists(string recurringJobId) { }
}
