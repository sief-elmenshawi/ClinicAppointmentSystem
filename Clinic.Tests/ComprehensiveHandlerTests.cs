using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Common.Behaviors;
using Clinic.Application.Features.Admin.Queries.GetAdminDashboard;
using Clinic.Application.Features.Appointments.Commands.CancelAppointment;
using Clinic.Application.Features.Appointments.Commands.CompleteAppointment;
using Clinic.Application.Features.Appointments.Commands.ConfirmAppointment;
using Clinic.Application.Features.Appointments.Commands.MarkNoShow;
using Clinic.Application.Features.Appointments.Commands.RateDoctor;
using Clinic.Application.Features.Appointments.Commands.RescheduleAppointment;
using Clinic.Application.Features.Auth.Commands.Login;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Persistence;
using Clinic.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Clinic.Application.Tests;

public class ComprehensiveHandlerTests
{
    private static TestApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TestApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TestApplicationDbContext(options);
    }

    private static DateTime NextSaturdayAt(int hour)
    {
        var today = DateTime.Now.Date;
        var daysUntilSaturday = ((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7;
        daysUntilSaturday = daysUntilSaturday == 0 ? 7 : daysUntilSaturday;
        return today.AddDays(daysUntilSaturday).AddHours(hour);
    }

    [Fact]
    public void PagedResult_ZeroPageSize_DoesNotDivideByZero()
    {
        var paged = new PagedResult<string> { TotalCount = 10, PageSize = 0, PageNumber = 1 };
        paged.TotalPages.Should().Be(0);
    }

    [Fact]
    public async Task RescheduleAppointment_NoShow_ReturnsConflict()
    {
        await using var context = CreateContext();
        var patient = new Patient { Id = 1, FullName = "Pat", ApplicationUserId = "pat-1" };
        var appt = new Appointment
        {
            Id = 1,
            DoctorId = 1,
            PatientId = 1,
            Patient = patient,
            AppointmentDateTime = NextSaturdayAt(10),
            Status = AppointmentStatus.NoShow
        };
        context.Patients.Add(patient);
        context.Appointments.Add(appt);
        await context.SaveChangesAsync();

        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns("pat-1");
        var cache = new Mock<ICacheService>();
        var handler = new RescheduleAppointmentCommandHandler(context, user.Object, cache.Object);

        var result = await handler.Handle(
            new RescheduleAppointmentCommand { AppointmentId = 1, NewDateTime = NextSaturdayAt(11) },
            CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public async Task RescheduleAppointment_Confirmed_EnqueuesOutboxAndResetsToPending()
    {
        await using var context = CreateContext();
        var doctor = new Doctor { Id = 1, FullName = "Dr", ApplicationUserId = "doc-1", SpecializationId = 1 };
        var patient = new Patient { Id = 1, FullName = "Pat", ApplicationUserId = "pat-1" };
        context.Doctors.Add(doctor);
        context.Patients.Add(patient);
        context.DoctorWorkingHours.Add(new DoctorWorkingHour
        {
            DoctorId = 1,
            DayOfWeek = DayOfWeek.Saturday,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(14, 0, 0),
            SlotDurationMinutes = 30
        });
        var appt = new Appointment
        {
            Id = 1,
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10),
            Status = AppointmentStatus.Confirmed
        };
        context.Appointments.Add(appt);
        await context.SaveChangesAsync();

        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns("pat-1");
        var cache = new Mock<ICacheService>();
        var handler = new RescheduleAppointmentCommandHandler(context, user.Object, cache.Object);

        var result = await handler.Handle(
            new RescheduleAppointmentCommand { AppointmentId = 1, NewDateTime = NextSaturdayAt(11) },
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        appt.Status.Should().Be(AppointmentStatus.Pending);
        context.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentRescheduled);
    }

    [Fact]
    public async Task CompleteAndCancel_NoShowAppointment_ReturnConflict()
    {
        await using var context = CreateContext();
        var doctor = new Doctor { Id = 1, FullName = "Dr", ApplicationUserId = "doc-1", SpecializationId = 1 };
        var patient = new Patient { Id = 1, FullName = "Pat", ApplicationUserId = "pat-1" };
        var appt = new Appointment
        {
            Id = 1,
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10),
            Status = AppointmentStatus.NoShow
        };
        context.Doctors.Add(doctor);
        context.Patients.Add(patient);
        context.Appointments.Add(appt);
        await context.SaveChangesAsync();

        var docUser = new Mock<ICurrentUserService>();
        docUser.Setup(u => u.UserId).Returns("doc-1");

        var completeHandler = new CompleteAppointmentCommandHandler(context, docUser.Object);
        var completeResult = await completeHandler.Handle(
            new CompleteAppointmentCommand { AppointmentId = 1, Notes = "Done" },
            CancellationToken.None);
        completeResult.IsSuccess.Should().BeFalse();
        completeResult.ErrorType.Should().Be(ErrorType.Conflict);

        var cancelHandler = new CancelAppointmentCommandHandler(context, docUser.Object, Mock.Of<IIdentityService>(), Mock.Of<ICacheService>());
        var cancelResult = await cancelHandler.Handle(new CancelAppointmentCommand(1), CancellationToken.None);
        cancelResult.IsSuccess.Should().BeFalse();
        cancelResult.ErrorType.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public async Task CancelAppointment_Pending_EnqueuesCancellationOutbox()
    {
        await using var context = CreateContext();
        var doctor = new Doctor { Id = 1, FullName = "Dr", ApplicationUserId = "doc-1", SpecializationId = 1 };
        var patient = new Patient { Id = 1, FullName = "Pat", ApplicationUserId = "pat-1" };
        var appt = new Appointment
        {
            Id = 1,
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10),
            Status = AppointmentStatus.Pending
        };
        context.Doctors.Add(doctor);
        context.Patients.Add(patient);
        context.Appointments.Add(appt);
        await context.SaveChangesAsync();

        var patUser = new Mock<ICurrentUserService>();
        patUser.Setup(u => u.UserId).Returns("pat-1");
        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.GetUserEmailAsync("pat-1")).ReturnsAsync("pat@test.com");

        var cancelHandler = new CancelAppointmentCommandHandler(context, patUser.Object, identity.Object, Mock.Of<ICacheService>());
        var result = await cancelHandler.Handle(new CancelAppointmentCommand(1), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        appt.Status.Should().Be(AppointmentStatus.Cancelled);
        context.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentCancelled);
    }

    [Fact]
    public async Task ConfirmCompleteAndRate_FullLifecycle_Succeeds()
    {
        await using var context = CreateContext();
        var doctor = new Doctor { Id = 1, FullName = "Dr. A", ApplicationUserId = "doc-1", SpecializationId = 1 };
        var patient = new Patient { Id = 1, FullName = "Pat A", ApplicationUserId = "pat-1" };
        var appt = new Appointment
        {
            Id = 1,
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10),
            Status = AppointmentStatus.Pending
        };
        context.Doctors.Add(doctor);
        context.Patients.Add(patient);
        context.Appointments.Add(appt);
        await context.SaveChangesAsync();

        var docUser = new Mock<ICurrentUserService>();
        docUser.Setup(u => u.UserId).Returns("doc-1");
        var patUser = new Mock<ICurrentUserService>();
        patUser.Setup(u => u.UserId).Returns("pat-1");
        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.GetUserEmailAsync("pat-1")).ReturnsAsync("pat@test.com");

        var confirmHandler = new ConfirmAppointmentCommandHandler(
            context, docUser.Object, identity.Object, NullLogger<ConfirmAppointmentCommandHandler>.Instance, Mock.Of<ICacheService>());
        (await confirmHandler.Handle(new ConfirmAppointmentCommand(1), CancellationToken.None)).IsSuccess.Should().BeTrue();
        appt.Status.Should().Be(AppointmentStatus.Confirmed);
        context.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentConfirmed);

        var completeHandler = new CompleteAppointmentCommandHandler(context, docUser.Object);
        (await completeHandler.Handle(new CompleteAppointmentCommand { AppointmentId = 1, Notes = "Checkup ok" }, CancellationToken.None)).IsSuccess.Should().BeTrue();
        appt.Status.Should().Be(AppointmentStatus.Completed);

        var rateHandler = new RateDoctorCommandHandler(context, patUser.Object, Mock.Of<ICacheService>());
        var rateResult = await rateHandler.Handle(new RateDoctorCommand { AppointmentId = 1, Score = 5, Comment = "Great" }, CancellationToken.None);
        rateResult.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task MarkNoShow_PendingAppointment_UpdatesStatus()
    {
        await using var context = CreateContext();
        context.Doctors.Add(new Doctor { Id = 1, FullName = "Dr", ApplicationUserId = "doc-1", SpecializationId = 1 });
        var appt = new Appointment { Id = 1, DoctorId = 1, PatientId = 1, AppointmentDateTime = NextSaturdayAt(10), Status = AppointmentStatus.Pending };
        context.Appointments.Add(appt);
        await context.SaveChangesAsync();

        var docUser = new Mock<ICurrentUserService>();
        docUser.Setup(u => u.UserId).Returns("doc-1");
        var handler = new MarkNoShowCommandHandler(context, docUser.Object, Mock.Of<ICacheService>());

        var result = await handler.Handle(new MarkNoShowCommand(1), CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        appt.Status.Should().Be(AppointmentStatus.NoShow);
    }

    [Fact]
    public async Task CompleteAppointment_PendingStatus_ReturnsConflict()
    {
        await using var context = CreateContext();
        context.Doctors.Add(new Doctor { Id = 1, FullName = "Dr", ApplicationUserId = "doc-1", SpecializationId = 1 });
        context.Appointments.Add(new Appointment
        {
            Id = 1,
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10),
            Status = AppointmentStatus.Pending
        });
        await context.SaveChangesAsync();

        var docUser = new Mock<ICurrentUserService>();
        docUser.Setup(u => u.UserId).Returns("doc-1");
        var handler = new CompleteAppointmentCommandHandler(context, docUser.Object);

        var result = await handler.Handle(new CompleteAppointmentCommand { AppointmentId = 1, Notes = "Done" }, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public async Task AuditLoggingBehavior_RecordsFailureForResultFailureAndRedactsSensitiveData()
    {
        await using var context = CreateContext();
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns("user-1");

        var behavior = new AuditLoggingBehavior<LoginCommand, Result<AuthResultDto>>(context, user.Object);
        var request = new LoginCommand("secret@example.com", "MySecretPass1");

        var response = await behavior.Handle(
            request,
            _ => Task.FromResult(Result<AuthResultDto>.Failure("bad", ErrorType.Unauthorized)),
            CancellationToken.None);

        response.IsSuccess.Should().BeFalse();
        var log = await context.AuditLogs.SingleAsync();
        log.IsSuccessful.Should().BeFalse();
        log.RequestData.Should().NotContain("MySecretPass1");
        log.RequestData.Should().NotContain("secret@example.com");
        log.RequestData.Should().Contain("***REDACTED***");
    }

    [Fact]
    public async Task AdminDashboard_WaitingList_ExcludesFutureDays()
    {
        await using var context = CreateContext();
        var dept = new Department { Id = 1, Name = "Dental" };
        var spec = new Specialization { Id = 1, Name = "General", DepartmentId = 1 };
        var doc = new Doctor { Id = 1, FullName = "Dr A", SpecializationId = 1, ConsultationFee = 100 };
        var pat = new Patient { Id = 1, FullName = "Pat A" };
        var targetDate = new DateOnly(2026, 12, 10);

        context.Departments.Add(dept);
        context.Specializations.Add(spec);
        context.Doctors.Add(doc);
        context.Patients.Add(pat);
        context.Appointments.AddRange(
            new Appointment { Id = 1, DoctorId = 1, PatientId = 1, AppointmentDateTime = new DateTime(2026, 12, 10, 10, 0, 0), Status = AppointmentStatus.Pending },
            new Appointment { Id = 2, DoctorId = 1, PatientId = 1, AppointmentDateTime = new DateTime(2026, 12, 11, 10, 0, 0), Status = AppointmentStatus.Pending }
        );
        await context.SaveChangesAsync();

        var handler = new GetAdminDashboardQueryHandler(context, new DoctorDayService(context));
        var result = await handler.Handle(new GetAdminDashboardQuery(targetDate), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.WaitingList.Should().ContainSingle(w => w.Id == 1);
    }

    [Fact]
    public async Task OutboxProcessor_SmsFailure_DoesNotDuplicateNotificationOnRetry()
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

        var email = new Mock<IEmailService>();
        var sms = new Mock<ISmsSender>();
        sms.Setup(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("SMS gateway down"));

        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.UtcNow).Returns(DateTime.UtcNow);

        var processor = new OutboxProcessor(db, email.Object, sms.Object, clock.Object, NullLogger<OutboxProcessor>.Instance);
        await processor.ProcessPendingAsync();

        db.Notifications.Should().ContainSingle();
        var msg = await db.OutboxMessages.SingleAsync(m => m.Type == OutboxMessageTypes.AppointmentCreated);
        msg.ProcessedOnUtc.Should().NotBeNull();
        db.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.SendDoctorSms && m.ProcessedOnUtc == null);
    }
}
