using System.Text.Json;
using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Persistence;
using Clinic.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Clinic.Tests;

public class LocalDbE2ETests
{
    private static async Task<string?> ResolveMasterConnectionStringAsync()
    {
        var envConn = Environment.GetEnvironmentVariable("CLINIC_E2E_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(envConn))
        {
            await using var conn = new SqlConnection(envConn);
            await conn.OpenAsync();
            return envConn;
        }

        if (!OperatingSystem.IsWindows())
            return null;

        const string localDbMaster =
            "Server=(localdb)\\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=3";
        try
        {
            await using var conn = new SqlConnection(localDbMaster);
            await conn.OpenAsync();
            return localDbMaster;
        }
        catch
        {
            return null;
        }
    }

    [Fact]
    public async Task SqlServerLocalDb_Migrations_UniqueIndex_And_OutboxUpdLock_Work()
    {
        var masterConn = await ResolveMasterConnectionStringAsync();
        if (string.IsNullOrWhiteSpace(masterConn))
            return;

        var dbName = "ClinicE2E_" + Guid.NewGuid().ToString("N");
        var builder = new SqlConnectionStringBuilder(masterConn)
        {
            InitialCatalog = dbName,
            MultipleActiveResultSets = true
        };

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using var db = new ApplicationDbContext(options);
        try
        {
            await db.Database.MigrateAsync();

            var dept = new Department { Name = "LocalDb Dental" };
            var spec = new Specialization { Name = "LocalDb Spec", Department = dept };
            var doc = new Doctor { FullName = "Dr Local", ApplicationUserId = "doc-ldb", Specialization = spec };
            var pat = new Patient { FullName = "Pat Local", ApplicationUserId = "pat-ldb" };
            db.AddRange(dept, spec, doc, pat);
            await db.SaveChangesAsync();

            // Verify filtered unique index triggers real SqlException (2601/2627).
            var slot = new DateTime(2026, 12, 22, 10, 0, 0);
            db.Appointments.Add(new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = slot, Status = AppointmentStatus.Pending });
            await db.SaveChangesAsync();

            db.Appointments.Add(new Appointment { DoctorId = doc.Id, PatientId = pat.Id, AppointmentDateTime = slot, Status = AppointmentStatus.Pending });
            var act = async () => await db.SaveChangesAsync();
            var ex = await act.Should().ThrowAsync<DbUpdateException>();
            DbExceptionHelper.IsUniqueConstraintViolation(ex.Which).Should().BeTrue();

            db.ChangeTracker.Clear();

            // Verify OutboxProcessor WITH (UPDLOCK, READPAST) on real SQL Server.
            db.OutboxMessages.Add(new OutboxMessage
            {
                Type = OutboxMessageTypes.AppointmentCreated,
                Payload = JsonSerializer.Serialize(new AppointmentCreatedOutbox(
                    1, doc.Id, "Pat Local", "pat@local.test", slot))
            });
            await db.SaveChangesAsync();

            var clock = new Mock<IClinicClock>();
            clock.Setup(c => c.UtcNow).Returns(DateTime.UtcNow);
            var email = new Mock<IEmailService>();
            var processor = new OutboxProcessor(db, email.Object, Mock.Of<ISmsSender>(), clock.Object, NullLogger<OutboxProcessor>.Instance);
            await processor.ProcessPendingAsync();

            var stored = await db.OutboxMessages.AsNoTracking().SingleAsync();
            stored.Error.Should().BeNull();
            stored.Attempts.Should().Be(0);
            stored.ProcessedOnUtc.Should().NotBeNull();
            (await db.Notifications.AsNoTracking().CountAsync()).Should().Be(1);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
