using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Clinic.API;
using Clinic.API.Hubs;
using Clinic.API.Services;
using Clinic.Application;
using Clinic.Application.Interfaces;
using Clinic.Infrastructure;
using Clinic.Infrastructure.Persistence;
using Clinic.Infrastructure.Persistence.Seed;
using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting Clinic API");

    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, configuration) =>
        configuration.ReadFrom.Configuration(context.Configuration));

    builder.Services.AddControllers();
    builder.Services.AddSignalR();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Clinic Appointment System API",
            Version = "v1"
        });

        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Enter JWT Bearer token."
        });

        options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
    });
    builder.Services.AddProblemDetails();

    builder.Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = ApiVersionReader.Combine(
            new UrlSegmentApiVersionReader(),
            new HeaderApiVersionReader("x-api-version"),
            new QueryStringApiVersionReader("api-version"));
    }).AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });

    builder.Services.AddResponseCompression(options =>
    {
        options.EnableForHttps = true;
        options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
        options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    });

    builder.Services.AddInfrastructureServices(builder.Configuration);
    builder.Services.AddApplicationServices();
    builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();

    var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService("Clinic.API"))
        .WithTracing(tracing =>
        {
            tracing.AddAspNetCoreInstrumentation()
                   .AddHttpClientInstrumentation();
            if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
        })
        .WithMetrics(metrics =>
        {
            metrics.AddAspNetCoreInstrumentation()
                   .AddHttpClientInstrumentation()
                   .AddMeter("Clinic.API");
            if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                metrics.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
        });

    var rateLimitingEnabled = !builder.Configuration.GetValue<bool>("DisableRateLimiting");
    if (rateLimitingEnabled)
    {
        static string GetClientPartitionKey(HttpContext context) =>
            context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy("AuthPolicy", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));

            options.AddPolicy("PublicReadPolicy", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientPartitionKey(context),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));

            options.AddPolicy("AuthenticatedWritePolicy", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetClientPartitionKey(context),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));
        });
    }

    var allowedOrigins = builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>() ?? [];

    builder.Services.AddCors(options =>
    {
        options.AddPolicy("Frontend", policy =>
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod();
            if (allowedOrigins.Length > 0 && !allowedOrigins.Contains("*"))
                policy.AllowCredentials();
        });
    });

    builder.Services.AddLocalization();

    var app = builder.Build();

    var supportedCultures = new[] { new CultureInfo("en"), new CultureInfo("ar") };
    var localizationOptions = new RequestLocalizationOptions
    {
        DefaultRequestCulture = new RequestCulture("en"),
        SupportedCultures = supportedCultures,
        SupportedUICultures = supportedCultures
    };
    localizationOptions.RequestCultureProviders = new IRequestCultureProvider[]
    {
        new QueryStringRequestCultureProvider(),
        new AcceptLanguageHeaderRequestCultureProvider()
    };

    var forwardedHeadersOptions = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    };

    if (builder.Configuration.GetValue<bool>("ForwardedHeaders:TrustAllProxies"))
    {
        forwardedHeadersOptions.KnownIPNetworks.Clear();
        forwardedHeadersOptions.KnownProxies.Clear();
    }
    else
    {
        var knownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        foreach (var proxyIp in knownProxies)
        {
            if (IPAddress.TryParse(proxyIp, out var ip))
                forwardedHeadersOptions.KnownProxies.Add(ip);
        }

        var knownNetworks = builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];
        foreach (var cidr in knownNetworks)
        {
            if (System.Net.IPNetwork.TryParse(cidr, out var network))
                forwardedHeadersOptions.KnownIPNetworks.Add(network);
        }
    }

    app.UseForwardedHeaders(forwardedHeadersOptions);
    app.UseRequestLocalization(localizationOptions);
    app.UseSerilogRequestLogging();
    app.UseMiddleware<Clinic.API.Middlewares.ExceptionHandlingMiddleware>();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    if (!app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("HttpsRedirection:Enabled"))
    {
        app.UseHttpsRedirection();
    }

    app.UseResponseCompression();
    app.UseCors("Frontend");
    app.UseAuthentication();
    if (rateLimitingEnabled)
    {
        app.UseRateLimiter();
    }
    app.UseAuthorization();

    var hangfireEnabled = !builder.Configuration.GetValue<bool>("DisableHangfire") && !builder.Configuration.GetValue<bool>("UseInMemoryDatabase");
    if (hangfireEnabled)
    {
        app.UseHangfireDashboard("/hangfire", new DashboardOptions
        {
            Authorization = new[] { new HangfireAdminAuthFilter() }
        });
    }

    app.MapControllers();
    app.MapHub<NotificationsHub>("/hubs/notifications");
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") });
    app.MapHealthChecks("/health");

    var useInMemory = builder.Configuration.GetValue<bool>("UseInMemoryDatabase");
    var applyMigrations = (app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
                          && !useInMemory;
    var seedDemoData = app.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Database:SeedOnStartup");
    if (!useInMemory)
    {
        using var scope = app.Services.CreateScope();
        if (applyMigrations)
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync();
        }

        await RoleSeeder.SeedRolesAsync(scope.ServiceProvider);
        await AdminSeeder.SeedAdminAsync(scope.ServiceProvider, builder.Configuration, app.Environment.IsDevelopment());

        if (seedDemoData)
        {
            await ClinicSeeder.SeedClinicsAndDoctorsAsync(scope.ServiceProvider);
        }
    }

    if (hangfireEnabled)
    {
        using var jobScope = app.Services.CreateScope();
        var recurringJobManager = jobScope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
        recurringJobManager.AddOrUpdate<IAppointmentCleanupService>(
            "cancel-stale-appointments",
            service => service.CancelStalePendingAppointmentsAsync(CancellationToken.None),
            Cron.Hourly);

        recurringJobManager.AddOrUpdate<IAppointmentReminderService>(
            "send-appointment-reminders",
            service => service.SendUpcomingAppointmentRemindersAsync(CancellationToken.None),
            "*/15 * * * *");

        recurringJobManager.AddOrUpdate<IRefreshTokenCleanupService>(
            "cleanup-refresh-tokens",
            service => service.CleanupExpiredTokensAsync(CancellationToken.None),
            Cron.Daily);

        recurringJobManager.AddOrUpdate<IOutboxProcessor>(
            "process-outbox-messages",
            service => service.ProcessPendingAsync(CancellationToken.None),
            "*/1 * * * *");
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Clinic API terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
