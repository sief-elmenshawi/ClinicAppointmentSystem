using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Infrastructure.Persistence;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>, IApplicationDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    protected ApplicationDbContext(DbContextOptions options)
        : base(options) { }

    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Specialization> Specializations => Set<Specialization>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<DoctorWorkingHour> DoctorWorkingHours => Set<DoctorWorkingHour>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<DoctorRating> DoctorRatings => Set<DoctorRating>();
    public DbSet<DoctorUnavailability> DoctorUnavailabilities => Set<DoctorUnavailability>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        builder.Entity<Doctor>().HasQueryFilter(d => !d.IsDeleted);
        builder.Entity<Patient>().HasQueryFilter(p => !p.IsDeleted);

        builder.Entity<Appointment>().HasQueryFilter(a => !a.Doctor.IsDeleted && !a.Patient.IsDeleted);
        builder.Entity<DoctorWorkingHour>().HasQueryFilter(w => !w.Doctor.IsDeleted);
        builder.Entity<DoctorRating>().HasQueryFilter(r => !r.Doctor.IsDeleted && !r.Patient.IsDeleted);
        builder.Entity<DoctorUnavailability>().HasQueryFilter(u => !u.Doctor.IsDeleted);
        builder.Entity<Notification>().HasQueryFilter(n =>
            (n.Doctor == null || !n.Doctor.IsDeleted)
            && (n.Patient == null || !n.Patient.IsDeleted));

        if (Database.IsNpgsql())
        {
            builder.Entity<Appointment>(entity =>
            {
                entity.HasIndex(a => new { a.DoctorId, a.AppointmentDateTime })
                    .IsUnique()
                    .HasFilter("\"Status\" <> 4");

                entity.Property(a => a.RowVersion)
                    .ValueGeneratedNever()
                    .IsConcurrencyToken(false);

                entity.Property<uint>("xmin")
                    .IsRowVersion();
            });
        }
    }
}
