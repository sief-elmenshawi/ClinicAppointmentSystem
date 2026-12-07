using Clinic.Application.Common;
using Clinic.Domain.Entities;
using Clinic.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;
using Xunit;

namespace Clinic.Tests;

public class PostgresSupportTests
{
    [Theory]
    [InlineData("Postgres", "Server=(localdb)\\MSSQLLocalDB;Database=ClinicDb", true)]
    [InlineData("PostgreSQL", null, true)]
    [InlineData("Npgsql", null, true)]
    [InlineData("SqlServer", "Server=(localdb)\\MSSQLLocalDB;Database=ClinicDb", false)]
    [InlineData(null, "postgresql://user:pass@ep-demo.neon.tech/neondb?sslmode=require", true)]
    [InlineData(null, "postgres://user:pass@localhost:5432/clinic", true)]
    [InlineData(null, "Host=localhost;Database=clinic;Username=postgres", true)]
    [InlineData(null, "Server=(localdb)\\MSSQLLocalDB;Database=ClinicDb", false)]
    public void IsPostgresProvider_DetectsExplicitAndConnectionStringProviders(
        string? configuredProvider, string? connectionString, bool expected)
    {
        ConnectionStringNormalizer.IsPostgresProvider(configuredProvider, connectionString)
            .Should().Be(expected);
    }

    [Fact]
    public void NormalizePostgres_ConvertsNeonUriToNpgsqlConnectionString()
    {
        const string neonUri =
            "postgresql://neondb_owner:p%40ss%2Fword@ep-cool-sky.us-east-2.aws.neon.tech/neondb?sslmode=require&channel_binding=require";

        var normalized = ConnectionStringNormalizer.NormalizePostgres(neonUri);
        var builder = new NpgsqlConnectionStringBuilder(normalized);

        builder.Host.Should().Be("ep-cool-sky.us-east-2.aws.neon.tech");
        builder.Port.Should().Be(5432);
        builder.Database.Should().Be("neondb");
        builder.Username.Should().Be("neondb_owner");
        builder.Password.Should().Be("p@ss/word");
        builder.SslMode.Should().Be(SslMode.Require);
        builder.ChannelBinding.Should().Be(ChannelBinding.Require);
    }

    [Fact]
    public void NormalizeRedis_ConvertsUpstashTlsUriToStackExchangeFormat()
    {
        const string upstashUri = "rediss://default:secret_tok%40n@us1-merry-panda.upstash.io:6379";

        var normalized = ConnectionStringNormalizer.NormalizeRedis(upstashUri);

        normalized.Should().Be("us1-merry-panda.upstash.io:6379,password=secret_tok@n,ssl=True,abortConnect=False");
    }

    [Fact]
    public void NormalizeRedis_PreservesCustomUsernameWhenPresent()
    {
        const string redisUri = "redis://clinicapp:pass123@redis.internal:6380";

        var normalized = ConnectionStringNormalizer.NormalizeRedis(redisUri);

        normalized.Should().Be("redis.internal:6380,user=clinicapp,password=pass123,abortConnect=False");
    }

    [Fact]
    public void IsUniqueConstraintViolation_DetectsPostgresSqlState23505()
    {
        var uniqueViolation = new PostgresException(
            messageText: "ERROR: 23505: duplicate key value violates unique constraint",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: "23505");
        var notNullViolation = new PostgresException(
            messageText: "ERROR: 23502: null value in column violates not-null constraint",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: "23502");

        DbExceptionHelper.IsUniqueConstraintViolation(new DbUpdateException("fail", uniqueViolation))
            .Should().BeTrue();
        DbExceptionHelper.IsUniqueConstraintViolation(new DbUpdateException("fail", notNullViolation))
            .Should().BeFalse();
    }

    [Fact]
    public void PostgresApplicationDbContext_ConfiguresXminFilteredIndexAndMatchesSnapshot()
    {
        var factory = new PostgresApplicationDbContextFactory();
        using var db = factory.CreateDbContext([]);

        var appointmentEntity = db.Model.FindEntityType(typeof(Appointment));
        appointmentEntity.Should().NotBeNull();

        var slotIndex = appointmentEntity!.GetIndexes()
            .Single(i => i.Properties.Select(p => p.Name).SequenceEqual(
                [nameof(Appointment.DoctorId), nameof(Appointment.AppointmentDateTime)]));

        slotIndex.IsUnique.Should().BeTrue();
        slotIndex.GetFilter().Should().Be("\"Status\" <> 4");

        var xminProp = appointmentEntity.FindProperty("xmin");
        xminProp.Should().NotBeNull();
        xminProp!.IsConcurrencyToken.Should().BeTrue();
        xminProp.ValueGenerated.Should().Be(ValueGenerated.OnAddOrUpdate);

        var rowVersionProp = appointmentEntity.FindProperty(nameof(Appointment.RowVersion));
        rowVersionProp.Should().NotBeNull();
        rowVersionProp!.IsConcurrencyToken.Should().BeFalse();
        rowVersionProp.ValueGenerated.Should().Be(ValueGenerated.Never);

        db.Database.HasPendingModelChanges().Should().BeFalse();
    }
}
