using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Clinic.Infrastructure.Identity;
using Clinic.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Clinic.Tests;

public class ApiIntegrationTests : IClassFixture<ClinicApiFactory>
{
    private readonly ClinicApiFactory _factory;
    public ApiIntegrationTests(ClinicApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_Endpoints_Return_Ok()
    {
        var client = _factory.CreateClient();
        var live = await client.GetAsync("/health/live");
        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task Register_Then_Login_Then_Refresh_And_Logout_Works()
    {
        var client = _factory.CreateClient();
        var email = $"user{Guid.NewGuid():N}@test.com";
        const string password = "P@ssw0rd1";

        var register = await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Test User",
            email,
            password,
            dateOfBirth = "1995-01-01T00:00:00"
        });
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginJson = await ReadJson(login);
        var accessToken = loginJson.GetProperty("accessToken").GetString();
        var refreshToken = loginJson.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        Assert.False(string.IsNullOrWhiteSpace(refreshToken));

        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken, accessToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var refreshJson = await ReadJson(refresh);
        var newRefreshToken = refreshJson.GetProperty("refreshToken").GetString()!;

        // Reusing rotated token triggers reuse detection and revokes the new token too.
        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken, accessToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        var useNewAfterReplay = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = newRefreshToken, accessToken });
        Assert.Equal(HttpStatusCode.Unauthorized, useNewAfterReplay.StatusCode);

        // Fresh login + logout revokes the refresh token.
        var login2 = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        var login2Json = await ReadJson(login2);
        var rt2 = login2Json.GetProperty("refreshToken").GetString()!;

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = rt2 });
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);

        var afterLogout = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = rt2 });
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Protected_Admin_Endpoint_Requires_Auth_And_Admin_Role()
    {
        var client = _factory.CreateClient();
        var unauth = await client.GetAsync("/api/doctors");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        var (email, password) = await SeedUserAsync(_factory, role: null);
        var token = await LoginAndGetTokenAsync(client, email, password);
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/doctors");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var forbidden = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var adminToken = await LoginAndGetTokenAsync(client, "admin@test.local", "P@ssw0rd!");
        using var req2 = new HttpRequestMessage(HttpMethod.Get, "/api/doctors");
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var ok = await client.SendAsync(req2);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Double_Booking_Same_Slot_Returns_Conflict()
    {
        var client = _factory.CreateClient();
        var (_, patientId, token) = await CreatePatientAndLoginAsync(_factory, client);
        var doctorId = await SeedDoctorWithSlotAsync(_factory);

        var slot = NextSaturdayAt(10);
        var body = new { doctorId, patientId, appointmentDateTime = slot };

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/appointments");
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req1.Content = JsonContent.Create(body);
        var first = await client.SendAsync(req1);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/appointments");
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req2.Content = JsonContent.Create(body);
        var second = await client.SendAsync(req2);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Localization_Returns_Arabic_Message_When_Requested()
    {
        var client = _factory.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login");
        req.Headers.AcceptLanguage.ParseAdd("ar");
        req.Content = JsonContent.Create(new { email = "missing@test.com", password = "bad" });
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("البريد الإلكتروني أو كلمة المرور غير صحيحة", body);
    }

    [Fact]
    public async Task Invalid_Password_Returns_ValidationProblemDetails()
    {
        var client = _factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Weak Pass User",
            email = $"weak{Guid.NewGuid():N}@test.com",
            password = "abcdef",
            dateOfBirth = "1995-01-01T00:00:00"
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var json = await ReadJson(res);
        Assert.True(json.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("Password", out _));
    }

    [Fact]
    public async Task Missing_Doctor_Available_Slots_Returns_NotFound()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/api/doctors/999999/available-slots?date=2026-12-12");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Create_Clinic_And_Specialization_Validates_Department_And_Duplicates()
    {
        var client = _factory.CreateClient();
        var adminToken = await LoginAndGetTokenAsync(client, "admin@test.local", "P@ssw0rd!");

        var specName = "Spec_" + Guid.NewGuid().ToString("N")[..8];
        using var createClinicReq = new HttpRequestMessage(HttpMethod.Post, "/api/clinics");
        createClinicReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        createClinicReq.Content = JsonContent.Create(new
        {
            name = "Clinic_" + Guid.NewGuid().ToString("N")[..8],
            specializationNames = new[] { specName }
        });
        var clinicRes = await client.SendAsync(createClinicReq);
        Assert.Equal(HttpStatusCode.OK, clinicRes.StatusCode);
        var departmentId = int.Parse(await clinicRes.Content.ReadAsStringAsync());

        // Duplicate specialization in another clinic returns Conflict instead of 500.
        using var dupClinicReq = new HttpRequestMessage(HttpMethod.Post, "/api/clinics");
        dupClinicReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        dupClinicReq.Content = JsonContent.Create(new
        {
            name = "Clinic2_" + Guid.NewGuid().ToString("N")[..8],
            specializationNames = new[] { specName }
        });
        var dupClinicRes = await client.SendAsync(dupClinicReq);
        Assert.Equal(HttpStatusCode.Conflict, dupClinicRes.StatusCode);

        // Creating specialization with valid departmentId succeeds.
        using var createSpecReq = new HttpRequestMessage(HttpMethod.Post, "/api/specializations");
        createSpecReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        createSpecReq.Content = JsonContent.Create(new
        {
            name = "Spec2_" + Guid.NewGuid().ToString("N")[..8],
            departmentId
        });
        var specRes = await client.SendAsync(createSpecReq);
        Assert.Equal(HttpStatusCode.OK, specRes.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_And_ProfileUpdate_And_AppointmentGetById_Work()
    {
        var client = _factory.CreateClient();
        var (email, patientId, token) = await CreatePatientAndLoginAsync(_factory, client);
        var doctorId = await SeedDoctorWithSlotAsync(_factory);

        // Update current patient profile.
        using var updatePatReq = new HttpRequestMessage(HttpMethod.Put, "/api/patients/me");
        updatePatReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        updatePatReq.Content = JsonContent.Create(new
        {
            fullName = "Updated Patient",
            dateOfBirth = "1991-02-02T00:00:00",
            medicalHistory = "None"
        });
        var updatePatRes = await client.SendAsync(updatePatReq);
        Assert.Equal(HttpStatusCode.OK, updatePatRes.StatusCode);

        // Book appointment and fetch by id.
        var slot = NextSaturdayAt(11);
        using var bookReq = new HttpRequestMessage(HttpMethod.Post, "/api/appointments");
        bookReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        bookReq.Content = JsonContent.Create(new { doctorId, patientId, appointmentDateTime = slot });
        var bookRes = await client.SendAsync(bookReq);
        Assert.Equal(HttpStatusCode.OK, bookRes.StatusCode);
        var appointmentId = int.Parse(await bookRes.Content.ReadAsStringAsync());

        using var getApptReq = new HttpRequestMessage(HttpMethod.Get, $"/api/appointments/{appointmentId}");
        getApptReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var getApptRes = await client.SendAsync(getApptReq);
        Assert.Equal(HttpStatusCode.OK, getApptRes.StatusCode);

        // Change password and verify old refresh token is revoked + new password works.
        var preChangeLogin = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "P@ssw0rd1" });
        var oldRefreshToken = (await ReadJson(preChangeLogin)).GetProperty("refreshToken").GetString()!;

        using var changePassReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password");
        changePassReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        changePassReq.Content = JsonContent.Create(new { currentPassword = "P@ssw0rd1", newPassword = "NewP@ssw0rd2" });
        var changePassRes = await client.SendAsync(changePassReq);
        Assert.Equal(HttpStatusCode.OK, changePassRes.StatusCode);

        var refreshAfterChange = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = oldRefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterChange.StatusCode);

        // Existing access token issued before password change is immediately rejected via SecurityStamp check.
        using var oldTokenReq = new HttpRequestMessage(HttpMethod.Get, "/api/patients/me");
        oldTokenReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var oldTokenRes = await client.SendAsync(oldTokenReq);
        Assert.Equal(HttpStatusCode.Unauthorized, oldTokenRes.StatusCode);

        var relogin = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "NewP@ssw0rd2" });
        Assert.Equal(HttpStatusCode.OK, relogin.StatusCode);
        var newAccessToken = (await ReadJson(relogin)).GetProperty("accessToken").GetString()!;

        using var newTokenReq = new HttpRequestMessage(HttpMethod.Get, "/api/patients/me");
        newTokenReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", newAccessToken);
        var newTokenRes = await client.SendAsync(newTokenReq);
        Assert.Equal(HttpStatusCode.OK, newTokenRes.StatusCode);
    }

    [Fact]
    public async Task DeleteDoctor_RevokesAccessToken_And_RestoreDoctor_ReactivatesAccount()
    {
        var client = _factory.CreateClient();
        var adminToken = await LoginAndGetTokenAsync(client, "admin@test.local", "P@ssw0rd!");

        var docEmail = $"docrestore{Guid.NewGuid():N}@test.com";
        var doctorId = await SeedDoctorWithCredentialsAsync(_factory, docEmail, "P@ssw0rd1");
        var docToken = await LoginAndGetTokenAsync(client, docEmail, "P@ssw0rd1");

        // Active doctor can access /me.
        using var meReq1 = new HttpRequestMessage(HttpMethod.Get, "/api/doctors/me");
        meReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", docToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(meReq1)).StatusCode);

        // Admin deletes doctor -> old token immediately rejected with 401.
        using var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/doctors/{doctorId}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(delReq)).StatusCode);

        using var meReqAfterDelete = new HttpRequestMessage(HttpMethod.Get, "/api/doctors/me");
        meReqAfterDelete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", docToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(meReqAfterDelete)).StatusCode);

        // Deleted doctor appears in /api/doctors/deleted.
        using var deletedListReq = new HttpRequestMessage(HttpMethod.Get, "/api/doctors/deleted");
        deletedListReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deletedListRes = await client.SendAsync(deletedListReq);
        Assert.Equal(HttpStatusCode.OK, deletedListRes.StatusCode);
        var deletedJson = await ReadJson(deletedListRes);
        Assert.Contains(doctorId, deletedJson.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));

        // Admin restores doctor -> doctor can log in again.
        using var restoreReq = new HttpRequestMessage(HttpMethod.Post, $"/api/doctors/{doctorId}/restore");
        restoreReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(restoreReq)).StatusCode);

        var reloginDocToken = await LoginAndGetTokenAsync(client, docEmail, "P@ssw0rd1");
        using var meReqAfterRestore = new HttpRequestMessage(HttpMethod.Get, "/api/doctors/me");
        meReqAfterRestore.Headers.Authorization = new AuthenticationHeaderValue("Bearer", reloginDocToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(meReqAfterRestore)).StatusCode);
    }

    [Fact]
    public async Task WorkingHours_And_OutboxDeadLetters_Endpoints_Work()
    {
        var client = _factory.CreateClient();
        var adminToken = await LoginAndGetTokenAsync(client, "admin@test.local", "P@ssw0rd!");
        var doctorId = await SeedDoctorWithSlotAsync(_factory);

        var whRes = await client.GetAsync($"/api/doctors/{doctorId}/working-hours");
        Assert.Equal(HttpStatusCode.OK, whRes.StatusCode);
        var whJson = await ReadJson(whRes);
        Assert.Equal(1, whJson.GetArrayLength());
        var whId = whJson[0].GetProperty("id").GetInt32();

        using var delWhReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/doctors/{doctorId}/working-hours/{whId}");
        delWhReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delWhRes = await client.SendAsync(delWhReq);
        Assert.Equal(HttpStatusCode.OK, delWhRes.StatusCode);

        using var deadLetterReq = new HttpRequestMessage(HttpMethod.Get, "/api/AdminDashboard/outbox-dead-letters");
        deadLetterReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deadLetterRes = await client.SendAsync(deadLetterReq);
        Assert.Equal(HttpStatusCode.OK, deadLetterRes.StatusCode);

        using var auditReq = new HttpRequestMessage(HttpMethod.Get, "/api/AdminDashboard/audit-logs?pageNumber=1&pageSize=10");
        auditReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var auditRes = await client.SendAsync(auditReq);
        Assert.Equal(HttpStatusCode.OK, auditRes.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_And_ConfirmEmail_Endpoints_Work()
    {
        var client = _factory.CreateClient();
        var (email, _, token) = await CreatePatientAndLoginAsync(_factory, client);

        var forgotRes = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.OK, forgotRes.StatusCode);

        // Non-existent email also returns OK to prevent user enumeration.
        var forgotMissingRes = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "nobody@test.com" });
        Assert.Equal(HttpStatusCode.OK, forgotMissingRes.StatusCode);

        // Patient can access notifications endpoint.
        using var patNotifsReq = new HttpRequestMessage(HttpMethod.Get, "/api/notifications");
        patNotifsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var patNotifsRes = await client.SendAsync(patNotifsReq);
        Assert.Equal(HttpStatusCode.OK, patNotifsRes.StatusCode);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        return doc.RootElement.Clone();
    }

    private static async Task<string> LoginAndGetTokenAsync(HttpClient client, string email, string password)
    {
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        login.EnsureSuccessStatusCode();
        var json = await ReadJson(login);
        return json.GetProperty("accessToken").GetString()!;
    }

    private static async Task<(string email, string password)> SeedUserAsync(ClinicApiFactory factory, string? role)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (role is not null && !await roleManager.RoleExistsAsync(role))
            await roleManager.CreateAsync(new IdentityRole(role));
        var email = $"u{Guid.NewGuid():N}@test.com";
        const string password = "P@ssw0rd1";
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        var result = await userManager.CreateAsync(user, password);
        Assert.True(result.Succeeded, string.Join(";", result.Errors.Select(e => e.Description)));
        if (role is not null) await userManager.AddToRoleAsync(user, role);
        return (email, password);
    }

    private static async Task<(string email, int patientId, string token)> CreatePatientAndLoginAsync(ClinicApiFactory factory, HttpClient client)
    {
        var email = $"patient{Guid.NewGuid():N}@test.com";
        const string password = "P@ssw0rd1";
        var reg = await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Patient Test", email, password, dateOfBirth = "1990-01-01T00:00:00"
        });
        reg.EnsureSuccessStatusCode();
        var token = await LoginAndGetTokenAsync(client, email, password);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.FirstAsync(u => u.Email == email);
        var p = await db.Patients.FirstAsync(x => x.ApplicationUserId == user.Id);
        return (email, p.Id, token);
    }

    private static Task<int> SeedDoctorWithSlotAsync(ClinicApiFactory factory)
        => SeedDoctorWithCredentialsAsync(factory, $"doc{Guid.NewGuid():N}@test.com", "P@ssw0rd1");

    private static async Task<int> SeedDoctorWithCredentialsAsync(ClinicApiFactory factory, string email, string password)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (!await roleManager.RoleExistsAsync("Doctor")) await roleManager.CreateAsync(new IdentityRole("Doctor"));

        var dept = new Clinic.Domain.Entities.Department { Name = "Dept_" + Guid.NewGuid().ToString("N")[..6] };
        db.Departments.Add(dept);
        await db.SaveChangesAsync();

        var spec = new Clinic.Domain.Entities.Specialization { Name = "General" + Guid.NewGuid().ToString("N")[..6], DepartmentId = dept.Id };
        db.Specializations.Add(spec);
        await db.SaveChangesAsync();

        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        var created = await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded);
        await userManager.AddToRoleAsync(user, "Doctor");

        var doctor = new Clinic.Domain.Entities.Doctor { FullName = "Dr Test", ApplicationUserId = user.Id, SpecializationId = spec.Id, ConsultationFee = 200 };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();
        db.DoctorWorkingHours.Add(new Clinic.Domain.Entities.DoctorWorkingHour { DoctorId = doctor.Id, DayOfWeek = DayOfWeek.Saturday, StartTime = new TimeSpan(9, 0, 0), EndTime = new TimeSpan(12, 0, 0), SlotDurationMinutes = 30 });
        await db.SaveChangesAsync();
        return doctor.Id;
    }

    private static DateTime NextSaturdayAt(int hour, int minute = 0)
    {
        var localToday = DateTime.Now.Date;
        var daysUntilSaturday = ((int)DayOfWeek.Saturday - (int)localToday.DayOfWeek + 7) % 7;
        daysUntilSaturday = daysUntilSaturday == 0 ? 7 : daysUntilSaturday;
        return localToday.AddDays(daysUntilSaturday).AddHours(hour).AddMinutes(minute);
    }
}

public class ClinicApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = "ClinicTests_" + Guid.NewGuid().ToString("N");

    static ClinicApiFactory()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
        Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Development");
        Environment.SetEnvironmentVariable("UseInMemoryDatabase", "true");
        Environment.SetEnvironmentVariable("DisableHangfire", "true");
        Environment.SetEnvironmentVariable("DisableRateLimiting", "true");
        Environment.SetEnvironmentVariable("Database__ApplyMigrationsOnStartup", "false");
        Environment.SetEnvironmentVariable("Database__SeedOnStartup", "false");
        Environment.SetEnvironmentVariable("JwtSettings__Secret", "THIS_IS_A_TEST_SECRET_KEY_1234567890_ABCD");
        Environment.SetEnvironmentVariable("JwtSettings__Issuer", "ClinicAPI");
        Environment.SetEnvironmentVariable("JwtSettings__Audience", "ClinicAPIUsers");
        Environment.SetEnvironmentVariable("JwtSettings__ExpiryMinutes", "60");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((context, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = _dbName,
                ["DisableHangfire"] = "true",
                ["DisableRateLimiting"] = "true",
                ["Database:ApplyMigrationsOnStartup"] = "false",
                ["Database:SeedOnStartup"] = "false",
                ["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\MSSQLLocalDB;Database=ClinicTest;Trusted_Connection=True;TrustServerCertificate=True",
                ["JwtSettings:Secret"] = "THIS_IS_A_TEST_SECRET_KEY_1234567890_ABCD",
                ["JwtSettings:Issuer"] = "ClinicAPI",
                ["JwtSettings:Audience"] = "ClinicAPIUsers",
                ["JwtSettings:ExpiryMinutes"] = "60",
                ["Cors:AllowedOrigins:0"] = "http://localhost:5173"
            });
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureHostConfiguration(config =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = _dbName,
                ["DisableHangfire"] = "true",
                ["DisableRateLimiting"] = "true",
                ["JwtSettings:Secret"] = "THIS_IS_A_TEST_SECRET_KEY_1234567890_ABCD",
                ["JwtSettings:Issuer"] = "ClinicAPI",
                ["JwtSettings:Audience"] = "ClinicAPIUsers",
                ["JwtSettings:ExpiryMinutes"] = "60"
            });
        });

        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.EnsureCreated();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "Admin", "Doctor", "Patient" })
        {
            if (!roleManager.RoleExistsAsync(role).GetAwaiter().GetResult())
                roleManager.CreateAsync(new IdentityRole(role)).GetAwaiter().GetResult();
        }
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var adminEmail = "admin@test.local";
        var admin = userManager.FindByEmailAsync(adminEmail).GetAwaiter().GetResult();
        if (admin is null)
        {
            admin = new ApplicationUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
            var created = userManager.CreateAsync(admin, "P@ssw0rd!").GetAwaiter().GetResult();
            if (created.Succeeded) userManager.AddToRoleAsync(admin, "Admin").GetAwaiter().GetResult();
        }
        return host;
    }
}
