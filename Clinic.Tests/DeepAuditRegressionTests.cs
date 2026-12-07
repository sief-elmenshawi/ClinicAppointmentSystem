using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Common.Behaviors;
using Clinic.Application.Features.Appointments.Commands.ConfirmAppointment;
using Clinic.Application.Features.Auth.Commands.ChangePassword;
using Clinic.Application.Features.Auth.Commands.ResetPassword;
using Clinic.Application.Features.Clinics.Commands.CreateClinic;
using Clinic.Application.Features.Doctors.Commands.AddWorkingHour;
using Clinic.Application.Features.Doctors.Commands.DeleteDoctor;
using Clinic.Application.Features.Doctors.Queries.GetAvailableSlots;
using Clinic.Application.Interfaces;
using Clinic.Application.Tests;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure;
using Clinic.Infrastructure.Persistence;
using Clinic.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Clinic.Tests;

public class DeepAuditRegressionTests
{
    private static TestApplicationDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<TestApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TestApplicationDbContext(options);
    }

    private static DateTime NextSaturdayAt(int hour, int minute = 0)
    {
        var today = DateTime.Now.Date;
        var daysUntilSaturday = ((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7;
        daysUntilSaturday = daysUntilSaturday == 0 ? 7 : daysUntilSaturday;
        return today.AddDays(daysUntilSaturday).AddHours(hour).AddMinutes(minute);
    }

    [Fact]
    public async Task AppointmentSlotChecker_RejectsSlotExtendingPastShiftEnd()
    {
        await using var context = CreateInMemoryContext();
        context.DoctorWorkingHours.Add(new DoctorWorkingHour
        {
            DoctorId = 1,
            DayOfWeek = DayOfWeek.Saturday,
            StartTime = TimeSpan.FromHours(10),
            EndTime = new TimeSpan(11, 20, 0),
            SlotDurationMinutes = 30
        });
        await context.SaveChangesAsync();

        var validSlot = NextSaturdayAt(10, 30);
        (await AppointmentSlotChecker.ValidateSlotAsync(context, 1, validSlot, null, false, CancellationToken.None))
            .IsSuccess.Should().BeTrue();

        // 11:00 + 30m = 11:30 > 11:20 EndTime -> must be rejected.
        var overflowSlot = NextSaturdayAt(11, 0);
        var res = await AppointmentSlotChecker.ValidateSlotAsync(context, 1, overflowSlot, null, false, CancellationToken.None);
        res.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task WorkingHour_Midnight24Hours_ValidatesAndGeneratesSlotsWithoutThrowing()
    {
        var validator = new AddWorkingHourCommandValidator();

        (await validator.ValidateAsync(new AddWorkingHourCommand
        {
            DoctorId = 1, DayOfWeek = DayOfWeek.Saturday,
            StartTime = TimeSpan.FromHours(-1), EndTime = TimeSpan.FromHours(10), SlotDurationMinutes = 30
        })).IsValid.Should().BeFalse();

        (await validator.ValidateAsync(new AddWorkingHourCommand
        {
            DoctorId = 1, DayOfWeek = DayOfWeek.Saturday,
            StartTime = TimeSpan.FromHours(20), EndTime = TimeSpan.FromHours(25), SlotDurationMinutes = 30
        })).IsValid.Should().BeFalse();

        (await validator.ValidateAsync(new AddWorkingHourCommand
        {
            DoctorId = 1, DayOfWeek = DayOfWeek.Saturday,
            StartTime = TimeSpan.FromHours(22), EndTime = TimeSpan.FromHours(24), SlotDurationMinutes = 30
        })).IsValid.Should().BeTrue();

        await using var context = CreateInMemoryContext();
        var doc = new Doctor { Id = 1, FullName = "Dr Night", ApplicationUserId = "doc-night", SpecializationId = 1 };
        context.Doctors.Add(doc);
        context.DoctorWorkingHours.Add(new DoctorWorkingHour
        {
            DoctorId = 1, DayOfWeek = DayOfWeek.Saturday,
            StartTime = TimeSpan.FromHours(22), EndTime = TimeSpan.FromHours(24), SlotDurationMinutes = 30
        });
        await context.SaveChangesAsync();

        var sat = DateOnly.FromDateTime(NextSaturdayAt(0));
        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.Now).Returns(sat.ToDateTime(TimeOnly.MinValue));

        var slotsHandler = new GetAvailableSlotsQueryHandler(context, Mock.Of<ICacheService>(), clock.Object);
        var slotsRes = await slotsHandler.Handle(new GetAvailableSlotsQuery(1, sat), CancellationToken.None);
        slotsRes.IsSuccess.Should().BeTrue();
        slotsRes.Value.Should().HaveCount(4);

        var dayStatus = await new DoctorDayService(context).ComputeAsync(new List<Doctor> { doc }, sat, CancellationToken.None);
        dayStatus.Should().ContainSingle(d => d.AvailableCount == 4);
    }

    [Fact]
    public async Task OutboxProcessor_EmailFailureAfterSmsFailure_DoesNotPersistDuplicateSmsRetry()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);

        db.Departments.Add(new Department { Id = 1, Name = "Dental" });
        db.Specializations.Add(new Specialization { Id = 1, Name = "General", DepartmentId = 1 });
        db.Doctors.Add(new Doctor { Id = 1, FullName = "Dr A", SpecializationId = 1, PhoneNumber = "01000000000" });
        db.OutboxMessages.Add(new OutboxMessage
        {
            Type = OutboxMessageTypes.AppointmentCreated,
            Payload = JsonSerializer.Serialize(new AppointmentCreatedOutbox(
                10, 1, "Pat A", "pat@test.com", new DateTime(2026, 12, 15, 10, 0, 0)))
        });
        await db.SaveChangesAsync();

        var sms = new Mock<ISmsSender>();
        sms.Setup(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("SMS down"));

        var email = new Mock<IEmailService>();
        email.Setup(e => e.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("SMTP down"));

        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.UtcNow).Returns(DateTime.UtcNow);

        var processor = new OutboxProcessor(db, email.Object, sms.Object, clock.Object, NullLogger<OutboxProcessor>.Instance);
        await processor.ProcessPendingAsync();

        db.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentCreated && m.Attempts == 1);
        db.OutboxMessages.Should().NotContain(m => m.Type == OutboxMessageTypes.SendDoctorSms);
        db.Notifications.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePasswordAndResetPassword_RevokeActiveRefreshTokens()
    {
        await using var context = CreateInMemoryContext();
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        context.RefreshTokens.AddRange(
            new RefreshToken { Token = "t1", UserId = "u-1", ExpiresAt = now.AddDays(5), IsRevoked = false },
            new RefreshToken { Token = "t2", UserId = "u-2", ExpiresAt = now.AddDays(5), IsRevoked = false }
        );
        await context.SaveChangesAsync();

        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.UtcNow).Returns(now);

        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns("u-1");
        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.ChangePasswordAsync("u-1", "Old1!", "New1!"))
            .ReturnsAsync((true, (string?)null));
        identity.Setup(i => i.ResetPasswordAsync("u2@test.com", "tok", "New2!"))
            .ReturnsAsync((true, (string?)null));
        identity.Setup(i => i.GetUserIdByEmailAsync("u2@test.com")).ReturnsAsync("u-2");

        var changeHandler = new ChangePasswordCommandHandler(user.Object, identity.Object, context, clock.Object);
        (await changeHandler.Handle(new ChangePasswordCommand("Old1!", "New1!"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await context.RefreshTokens.FirstAsync(t => t.UserId == "u-1")).IsRevoked.Should().BeTrue();
        (await context.RefreshTokens.FirstAsync(t => t.UserId == "u-2")).IsRevoked.Should().BeFalse();

        var resetHandler = new ResetPasswordCommandHandler(identity.Object, context, clock.Object);
        (await resetHandler.Handle(new ResetPasswordCommand("u2@test.com", "tok", "New2!"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await context.RefreshTokens.FirstAsync(t => t.UserId == "u-2")).IsRevoked.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteDoctor_CancelsUpcomingAppointments_And_EnqueuesPatientCancellationOutbox()
    {
        await using var context = CreateInMemoryContext();
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        context.Doctors.Add(new Doctor { Id = 1, FullName = "Dr Del", ApplicationUserId = "doc-del", SpecializationId = 1 });
        context.Patients.Add(new Patient { Id = 1, FullName = "Pat A", ApplicationUserId = "pat-a" });
        context.Appointments.Add(new Appointment
        {
            Id = 10, DoctorId = 1, PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10), Status = AppointmentStatus.Confirmed
        });
        context.RefreshTokens.Add(new RefreshToken { Token = "doc-rt", UserId = "doc-del", ExpiresAt = now.AddDays(3), IsRevoked = false });
        await context.SaveChangesAsync();

        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.UtcNow).Returns(now);

        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.GetUserEmailsByIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string?> { ["pat-a"] = "pata@test.com" });

        var handler = new DeleteDoctorCommandHandler(context, identity.Object, clock.Object, Mock.Of<ICacheService>());
        var result = await handler.Handle(new DeleteDoctorCommand(1), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        (await context.Appointments.FirstAsync(a => a.Id == 10)).Status.Should().Be(AppointmentStatus.Cancelled);
        (await context.RefreshTokens.FirstAsync(t => t.UserId == "doc-del")).IsRevoked.Should().BeTrue();
        context.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentCancelled);
        identity.Verify(i => i.DeactivateUserAsync("doc-del"), Times.Once);
    }

    [Fact]
    public async Task ConfirmAppointment_WithoutEmail_StillEnqueuesOutboxAndDeliversInAppNotification()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);

        db.Departments.Add(new Department { Id = 1, Name = "Dental" });
        db.Specializations.Add(new Specialization { Id = 1, Name = "General", DepartmentId = 1 });
        db.Doctors.Add(new Doctor { Id = 1, FullName = "Dr C", ApplicationUserId = "doc-c", SpecializationId = 1 });
        db.Patients.Add(new Patient { Id = 1, FullName = "Pat C", ApplicationUserId = "pat-c" });
        db.Appointments.Add(new Appointment { Id = 1, DoctorId = 1, PatientId = 1, AppointmentDateTime = NextSaturdayAt(10), Status = AppointmentStatus.Pending });
        await db.SaveChangesAsync();

        var docUser = new Mock<ICurrentUserService>();
        docUser.Setup(u => u.UserId).Returns("doc-c");
        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.GetUserEmailAsync("pat-c")).ReturnsAsync((string?)null);

        var confirmHandler = new ConfirmAppointmentCommandHandler(
            db, docUser.Object, identity.Object, NullLogger<ConfirmAppointmentCommandHandler>.Instance, Mock.Of<ICacheService>());
        (await confirmHandler.Handle(new ConfirmAppointmentCommand(1), CancellationToken.None)).IsSuccess.Should().BeTrue();
        db.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentConfirmed);

        var email = new Mock<IEmailService>();
        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.UtcNow).Returns(DateTime.UtcNow);
        var processor = new OutboxProcessor(db, email.Object, Mock.Of<ISmsSender>(), clock.Object, NullLogger<OutboxProcessor>.Instance);
        await processor.ProcessPendingAsync();

        db.Notifications.Should().ContainSingle(n => n.PatientId == 1 && n.Type == "BookingConfirmed");
        email.Verify(e => e.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AuditLoggingBehavior_TruncatesOversizedRequestData()
    {
        await using var context = CreateInMemoryContext();
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns("admin-1");

        var behavior = new AuditLoggingBehavior<CreateClinicCommand, Result<int>>(context, user.Object);
        var hugeName = new string('A', 6000);
        await behavior.Handle(
            new CreateClinicCommand { Name = hugeName },
            _ => Task.FromResult(Result<int>.Success(1)),
            CancellationToken.None);

        var log = await context.AuditLogs.SingleAsync();
        log.RequestData!.Length.Should().BeLessThanOrEqualTo(4000);
    }

    [Fact]
    public void OptionsValidation_RejectsInvalidEnabledEmailOrSmsConfiguration()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["DisableHangfire"] = "true",
                ["JwtSettings:Secret"] = "THIS_IS_A_TEST_SECRET_KEY_1234567890_ABCD",
                ["JwtSettings:Issuer"] = "ClinicAPI",
                ["JwtSettings:Audience"] = "ClinicAPIUsers",
                ["JwtSettings:ExpiryMinutes"] = "15",
                ["EmailSettings:Enabled"] = "true",
                ["EmailSettings:Host"] = "",
                ["SmsSettings:Enabled"] = "true",
                ["SmsSettings:WebhookUrl"] = "not-a-valid-url"
            })
            .Build();

        services.AddInfrastructureServices(config);
        using var provider = services.BuildServiceProvider();

        var emailAct = () => _ = provider.GetRequiredService<IOptions<EmailSettings>>().Value;
        emailAct.Should().Throw<OptionsValidationException>();

        var smsAct = () => _ = provider.GetRequiredService<IOptions<SmsSettings>>().Value;
        smsAct.Should().Throw<OptionsValidationException>();
    }
}
