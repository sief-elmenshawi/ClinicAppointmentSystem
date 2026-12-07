using Clinic.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Clinic.Infrastructure.Persistence.Seed;

public static class AdminSeeder
{
    private const string DefaultDevEmail = "admin@clinic.com";
    private const string DefaultDevPassword = "P@ssw0rd";

    public static async Task SeedAdminAsync(
        IServiceProvider serviceProvider,
        IConfiguration? configuration = null,
        bool isDevelopment = false)
    {
        var adminEmail = configuration?["AdminSeed:Email"] ?? DefaultDevEmail;
        var adminPassword = configuration?["AdminSeed:Password"];

        if (string.IsNullOrWhiteSpace(adminPassword))
        {
            if (!isDevelopment)
                return;

            adminPassword = DefaultDevPassword;
        }

        var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existingAdmin = await userManager.FindByEmailAsync(adminEmail);
        if (existingAdmin is not null)
            return;

        var admin = new ApplicationUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(admin, adminPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Failed to seed admin user: {string.Join(", ", result.Errors.Select(e => e.Description))}");

        var roleResult = await userManager.AddToRoleAsync(admin, "Admin");
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(admin);
            throw new InvalidOperationException(
                $"Failed to assign Admin role: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");
        }
    }
}
