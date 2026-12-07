using Microsoft.EntityFrameworkCore;

namespace Clinic.Infrastructure.Persistence;

public class PostgresApplicationDbContext : ApplicationDbContext
{
    static PostgresApplicationDbContext()
    {
        // Allow Unspecified/Local DateTimes (e.g. Swagger DateOfBirth or AppointmentDateTime without 'Z') cleanly in Npgsql.
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    public PostgresApplicationDbContext(DbContextOptions<PostgresApplicationDbContext> options)
        : base(options)
    {
    }
}
