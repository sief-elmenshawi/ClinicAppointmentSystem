using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Features.Clinics.Commands.DeleteClinic;
using Clinic.Application.Features.Notifications.Commands.MarkNotificationsRead;
using Clinic.Application.Features.Notifications.Queries.GetMyNotifications;
using Clinic.Application.Features.Specializations.Commands.CreateSpecialization;
using Clinic.Application.Features.Specializations.Commands.DeleteSpecialization;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Persistence;
using Clinic.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Clinic.Tests;

public class RelationalDbTests
{
    private static async Task<(SqliteConnection Connection, ApplicationDbContext Db)> CreateSqliteDbAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return (connection, db);
    }

    [Fact]
    public async Task FilteredUniqueIndex_BlocksDuplicateActiveSlot_AndAllowsRebookingAfterCancel()
    {
        var (conn, db) = await CreateSqliteDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var dept = new Department { Name = "Dental" };
        var spec = new Specialization { Name = "General", Department = dept };
        var doc = new Doctor { FullName = "Dr A", ApplicationUserId = "doc-1", Specialization = spec };
        var pat1 = new Patient { FullName = "Pat 1", ApplicationUserId = "pat-1" };
        var pat2 = new Patient { FullName = "Pat 2", ApplicationUserId = "pat-2" };
        db.AddRange(dept, spec, doc, pat1, pat2);
        await db.SaveChangesAsync();

        var slot = new DateTime(2026, 12, 20, 10, 0, 0);
        var first = new Appointment { DoctorId = doc.Id, PatientId = pat1.Id, AppointmentDateTime = slot, Status = AppointmentStatus.Pending };
        db.Appointments.Add(first);
        await db.SaveChangesAsync();

        // Second non-cancelled appointment at same slot violates filtered unique index.
        db.Appointments.Add(new Appointment { DoctorId = doc.Id, PatientId = pat2.Id, AppointmentDateTime = slot, Status = AppointmentStatus.Pending });
        var act = async () => await db.SaveChangesAsync();
        var ex = await act.Should().ThrowAsync<DbUpdateException>();
        DbExceptionHelper.IsUniqueConstraintViolation(ex.Which).Should().BeTrue();

        db.ChangeTracker.Clear();

        // Cancel first appointment, then rebooking the same slot succeeds.
        var storedFirst = await db.Appointments.FirstAsync(a => a.Id == first.Id);
        storedFirst.Status = AppointmentStatus.Cancelled;
        await db.SaveChangesAsync();

        db.Appointments.Add(new Appointment { DoctorId = doc.Id, PatientId = pat2.Id, AppointmentDateTime = slot, Status = AppointmentStatus.Pending });
        await db.SaveChangesAsync();

        (await db.Appointments.CountAsync(a => a.DoctorId == doc.Id && a.Status != AppointmentStatus.Cancelled)).Should().Be(1);
    }

    [Fact]
    public async Task ForeignKey_EnforcedOnSpecialization_AndDeleteGuardsReturnConflict()
    {
        var (conn, db) = await CreateSqliteDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var cache = Mock.Of<ICacheService>();
        var dept = new Department { Name = "Cardiology Clinic" };
        db.Departments.Add(dept);
        await db.SaveChangesAsync();

        var createSpec = new CreateSpecializationCommandHandler(db, cache);
        var specRes = await createSpec.Handle(new CreateSpecializationCommand("Cardiology", dept.Id), CancellationToken.None);
        specRes.IsSuccess.Should().BeTrue();

        // Deleting clinic with existing specialization returns Conflict.
        var deleteClinic = new DeleteClinicCommandHandler(db, cache);
        var delClinicRes = await deleteClinic.Handle(new DeleteClinicCommand(dept.Id), CancellationToken.None);
        delClinicRes.IsSuccess.Should().BeFalse();
        delClinicRes.ErrorType.Should().Be(ErrorType.Conflict);

        // Deleting empty specialization succeeds, then deleting clinic succeeds.
        var deleteSpec = new DeleteSpecializationCommandHandler(db, cache);
        (await deleteSpec.Handle(new DeleteSpecializationCommand(specRes.Value), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await deleteClinic.Handle(new DeleteClinicCommand(dept.Id), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task RelationalCleanupServices_ExecuteUpdateAndDeleteQueriesWork()
    {
        var (conn, db) = await CreateSqliteDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var now = new DateTime(2026, 12, 10, 12, 0, 0);
        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.Now).Returns(now);
        clock.Setup(c => c.UtcNow).Returns(now);

        var dept = new Department { Name = "ENT" };
        var spec = new Specialization { Name = "ENT Spec", Department = dept };
        var doc = new Doctor { FullName = "Dr ENT", ApplicationUserId = "doc-ent", Specialization = spec };
        var pat = new Patient { FullName = "Pat ENT", ApplicationUserId = "pat-ent" };
        db.AddRange(dept, spec, doc, pat);
        await db.SaveChangesAsync();

        db.Appointments.AddRange(
            new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = now.AddHours(-1), Status = AppointmentStatus.Pending },
            new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = now.AddHours(2), Status = AppointmentStatus.Pending }
        );
        db.Notifications.Add(new Notification { DoctorId = doc.Id, Type = "NewBooking", Message = "Msg", IsRead = false });
        db.RefreshTokens.AddRange(
            new RefreshToken { Token = "expired", UserId = "u1", ExpiresAt = now.AddMinutes(-5), IsRevoked = false },
            new RefreshToken { Token = "revoked-valid", UserId = "u1", ExpiresAt = now.AddDays(1), IsRevoked = true }
        );
        await db.SaveChangesAsync();

        var cache = new Mock<ICacheService>();
        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.GetUserEmailsByIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string?> { ["pat-ent"] = "ent@test.com" });
        var apptCleanup = new AppointmentCleanupService(db, identity.Object, clock.Object, cache.Object, NullLogger<AppointmentCleanupService>.Instance);
        await apptCleanup.CancelStalePendingAppointmentsAsync();
        identity.Verify(i => i.GetUserEmailsByIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);

        var appts = await db.Appointments.AsNoTracking().OrderBy(a => a.AppointmentDateTime).ToListAsync();
        appts[0].Status.Should().Be(AppointmentStatus.Cancelled);
        appts[1].Status.Should().Be(AppointmentStatus.Pending);
        cache.Verify(c => c.RemoveAsync(CacheKeys.AvailableSlots(doc.Id, DateOnly.FromDateTime(now.AddHours(-1))), It.IsAny<CancellationToken>()), Times.Once);

        var tokenCleanup = new RefreshTokenCleanupService(db, clock.Object, NullLogger<RefreshTokenCleanupService>.Instance);
        await tokenCleanup.CleanupExpiredTokensAsync();
        (await db.RefreshTokens.AsNoTracking().ToListAsync()).Should().ContainSingle(t => t.Token == "revoked-valid");

        var docUser = new Mock<ICurrentUserService>();
        docUser.Setup(u => u.UserId).Returns("doc-ent");
        var markRead = new MarkNotificationsReadCommandHandler(db, docUser.Object, clock.Object);
        (await markRead.Handle(new MarkNotificationsReadCommand(), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await db.Notifications.AsNoTracking().SingleAsync()).IsRead.Should().BeTrue();
    }

    [Fact]
    public async Task OutboxProcessor_SmsFailure_EnqueuesIndependentRetryMessage()
    {
        var (conn, db) = await CreateSqliteDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var dept = new Department { Name = "Dental" };
        var spec = new Specialization { Name = "General", Department = dept };
        var doc = new Doctor { FullName = "Dr SMS", ApplicationUserId = "doc-sms", Specialization = spec, PhoneNumber = "01000000099" };
        db.AddRange(dept, spec, doc);
        await db.SaveChangesAsync();

        var original = new OutboxMessage
        {
            Type = OutboxMessageTypes.AppointmentCreated,
            Payload = JsonSerializer.Serialize(new AppointmentCreatedOutbox(
                5, doc.Id, "Pat SMS", "pat@test.com", new DateTime(2026, 12, 21, 10, 0, 0)))
        };
        db.OutboxMessages.Add(original);
        await db.SaveChangesAsync();

        var email = new Mock<IEmailService>();
        var sms = new Mock<ISmsSender>();
        sms.SetupSequence(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("Gateway timeout"))
            .Returns(Task.CompletedTask);

        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.UtcNow).Returns(DateTime.UtcNow);

        var processor = new OutboxProcessor(db, email.Object, sms.Object, clock.Object, NullLogger<OutboxProcessor>.Instance);

        // First run: original message processed, SMS retry message enqueued.
        await processor.ProcessPendingAsync();
        (await db.OutboxMessages.FirstAsync(m => m.Id == original.Id)).ProcessedOnUtc.Should().NotBeNull();
        var smsRetry = await db.OutboxMessages.SingleAsync(m => m.Type == OutboxMessageTypes.SendDoctorSms);
        smsRetry.ProcessedOnUtc.Should().BeNull();

        // Second run: SMS retry succeeds without duplicating email or DB notification.
        await processor.ProcessPendingAsync();
        (await db.OutboxMessages.FirstAsync(m => m.Id == smsRetry.Id)).ProcessedOnUtc.Should().NotBeNull();
        (await db.Notifications.CountAsync()).Should().Be(1);
        email.Verify(e => e.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task AppointmentReminderService_SendsReminderOnceWithin24Hours_AndDeliversPatientNotification()
    {
        var (conn, db) = await CreateSqliteDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var now = new DateTime(2026, 12, 10, 10, 0, 0);
        var clock = new Mock<IClinicClock>();
        clock.Setup(c => c.Now).Returns(now);
        clock.Setup(c => c.UtcNow).Returns(now);

        var dept = new Department { Name = "Neuro" };
        var spec = new Specialization { Name = "Neuro Spec", Department = dept };
        var doc = new Doctor { FullName = "Dr Neuro", ApplicationUserId = "doc-n", Specialization = spec };
        var pat = new Patient { FullName = "Pat Neuro", ApplicationUserId = "pat-n" };
        db.AddRange(dept, spec, doc, pat);
        await db.SaveChangesAsync();

        db.Appointments.AddRange(
            new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = now.AddHours(6), Status = AppointmentStatus.Confirmed },
            new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = now.AddHours(30), Status = AppointmentStatus.Confirmed },
            new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = now.AddHours(4), Status = AppointmentStatus.Pending }
        );
        await db.SaveChangesAsync();

        var identity = new Mock<IIdentityService>();
        identity.Setup(i => i.GetUserEmailsByIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string?> { ["pat-n"] = "patn@test.com" });

        var reminderSvc = new AppointmentReminderService(db, identity.Object, clock.Object, NullLogger<AppointmentReminderService>.Instance);
        await reminderSvc.SendUpcomingAppointmentRemindersAsync();
        identity.Verify(i => i.GetUserEmailsByIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);

        // Only the confirmed appointment within 24h gets queued.
        (await db.OutboxMessages.CountAsync(m => m.Type == OutboxMessageTypes.AppointmentReminder)).Should().Be(1);

        // Second run is idempotent because ReminderSentAtUtc was set.
        await reminderSvc.SendUpcomingAppointmentRemindersAsync();
        (await db.OutboxMessages.CountAsync(m => m.Type == OutboxMessageTypes.AppointmentReminder)).Should().Be(1);

        // OutboxProcessor delivers patient in-app notification + email.
        var email = new Mock<IEmailService>();
        var processor = new OutboxProcessor(db, email.Object, Mock.Of<ISmsSender>(), clock.Object, NullLogger<OutboxProcessor>.Instance);
        await processor.ProcessPendingAsync();

        var patUser = new Mock<ICurrentUserService>();
        patUser.Setup(u => u.UserId).Returns("pat-n");
        patUser.Setup(u => u.IsInRole("Patient")).Returns(true);

        var getNotifs = new GetMyNotificationsQueryHandler(db, patUser.Object);
        var notifsRes = await getNotifs.Handle(new GetMyNotificationsQuery(), CancellationToken.None);
        notifsRes.IsSuccess.Should().BeTrue();
        notifsRes.Value!.UnreadCount.Should().Be(1);
        notifsRes.Value.Items.Should().ContainSingle(n => n.Type == "Reminder");

        var markRead = new MarkNotificationsReadCommandHandler(db, patUser.Object, clock.Object);
        (await markRead.Handle(new MarkNotificationsReadCommand(), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await getNotifs.Handle(new GetMyNotificationsQuery(), CancellationToken.None)).Value!.UnreadCount.Should().Be(0);
    }
}
