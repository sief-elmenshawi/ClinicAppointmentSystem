using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using Clinic.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Clinic.Infrastructure.Persistence.Seed;

public static class ClinicSeeder
{
    private const string Password = "P@ssw0rd";

    private static readonly string[][] ClinicSpecs =
    {
        new[] { "Dental Clinic", "General Dentistry" },
        new[] { "Internal Medicine Clinic", "Internal Medicine" },
        new[] { "Pediatrics Clinic", "Pediatrics & Newborn Care" },
        new[] { "Cardiology Clinic", "Cardiology & Vascular" },
        new[] { "Orthopedics Clinic", "Orthopedic Surgery" },
        new[] { "Ophthalmology Clinic", "Eye Care & Surgery" },
        new[] { "Dermatology Clinic", "Dermatology" },
    };

    private static readonly (string Clinic, (string Name, decimal Fee, string Phone, (DayOfWeek, int, int)[] Hours)[] Doctors)[] ClinicDoctors =
    {
        ("Dental Clinic", new[]
        {
            ("Dr. Ahmed Samir", 150m, "01000000010", new[] { (DayOfWeek.Saturday, 10, 13), (DayOfWeek.Monday, 10, 13), (DayOfWeek.Tuesday, 17, 20) }),
            ("Dr. Mona Hassan", 180m, "01000000011", new[] { (DayOfWeek.Sunday, 11, 14), (DayOfWeek.Wednesday, 18, 21) }),
        }),
        ("Internal Medicine Clinic", new[]
        {
            ("Dr. Khaled Abdelrahman", 120m, "01000000012", new[] { (DayOfWeek.Saturday, 13, 16), (DayOfWeek.Tuesday, 10, 13), (DayOfWeek.Thursday, 10, 13) }),
            ("Dr. Sara Mahmoud", 130m, "01000000013", new[] { (DayOfWeek.Sunday, 15, 18), (DayOfWeek.Wednesday, 13, 16) }),
        }),
        ("Pediatrics Clinic", new[]
        {
            ("Dr. Mohamed Ibrahim", 140m, "01000000014", new[] { (DayOfWeek.Saturday, 9, 12), (DayOfWeek.Monday, 13, 16), (DayOfWeek.Thursday, 13, 16) }),
            ("Dr. Hala Mostafa", 150m, "01000000015", new[] { (DayOfWeek.Sunday, 10, 13), (DayOfWeek.Tuesday, 13, 16) }),
        }),
        ("Cardiology Clinic", new[]
        {
            ("Dr. Omar Abdelkafi", 250m, "01000000016", new[] { (DayOfWeek.Saturday, 11, 14), (DayOfWeek.Monday, 18, 21), (DayOfWeek.Wednesday, 13, 16) }),
            ("Dr. Nadia Kamel", 260m, "01000000017", new[] { (DayOfWeek.Sunday, 17, 20), (DayOfWeek.Thursday, 18, 21) }),
        }),
        ("Orthopedics Clinic", new[]
        {
            ("Dr. Tarek Fouad", 200m, "01000000018", new[] { (DayOfWeek.Saturday, 12, 15), (DayOfWeek.Tuesday, 17, 20), (DayOfWeek.Thursday, 10, 13) }),
            ("Dr. Sherif Adel", 210m, "01000000019", new[] { (DayOfWeek.Sunday, 13, 16), (DayOfWeek.Wednesday, 10, 13) }),
        }),
        ("Ophthalmology Clinic", new[]
        {
            ("Dr. Youssef Rashad", 170m, "01000000020", new[] { (DayOfWeek.Saturday, 10, 13), (DayOfWeek.Monday, 10, 13), (DayOfWeek.Wednesday, 17, 20) }),
            ("Dr. Mariam Sobhy", 180m, "01000000021", new[] { (DayOfWeek.Sunday, 11, 14), (DayOfWeek.Tuesday, 11, 14) }),
        }),
        ("Dermatology Clinic", new[]
        {
            ("Dr. Eman Arfa", 160m, "01000000022", new[] { (DayOfWeek.Saturday, 9, 12), (DayOfWeek.Monday, 9, 12), (DayOfWeek.Thursday, 16, 19) }),
            ("Dr. Hana Sami", 160m, "01000000023", new[] { (DayOfWeek.Sunday, 9, 12), (DayOfWeek.Wednesday, 16, 19) }),
        }),
    };

    public static async Task SeedClinicsAndDoctorsAsync(IServiceProvider serviceProvider)
    {
        var context = serviceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (await context.Departments.AnyAsync(d => d.Name == "Dental Clinic"))
            return;

        // 1) Departments + specializations
        var departments = new Dictionary<string, Department>();
        foreach (var pair in ClinicSpecs)
        {
            var department = new Department
            {
                Name = pair[0],
                Specializations = { new Specialization { Name = pair[1] } }
            };

            context.Departments.Add(department);
            departments[pair[0]] = department;
        }

        await context.SaveChangesAsync();

        // 2) Doctors (one save per doctor to keep identity + domain consistent)
        foreach (var clinicGroup in ClinicDoctors)
        {
            var department = departments[clinicGroup.Clinic];
            var specialization = department.Specializations.First();

            foreach (var doctorDef in clinicGroup.Doctors)
            {
                var email = ToEmail(doctorDef.Name);

                var existing = await userManager.FindByEmailAsync(email);
                if (existing is not null)
                    continue;

                var user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    PhoneNumber = doctorDef.Phone
                };

                var createResult = await userManager.CreateAsync(user, Password);
                if (!createResult.Succeeded)
                    throw new InvalidOperationException(
                        $"Seed doctor failed: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");

                var roleResult = await userManager.AddToRoleAsync(user, "Doctor");
                if (!roleResult.Succeeded)
                    throw new InvalidOperationException(
                        $"Seed role failed: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");

                var doctor = new Doctor
                {
                    FullName = doctorDef.Name,
                    ApplicationUserId = user.Id,
                    SpecializationId = specialization.Id,
                    ConsultationFee = doctorDef.Fee,
                    PhoneNumber = doctorDef.Phone
                };

                foreach (var (day, startHour, endHour) in doctorDef.Hours)
                {
                    doctor.WorkingHours.Add(new DoctorWorkingHour
                    {
                        DayOfWeek = day,
                        StartTime = TimeSpan.FromHours(startHour),
                        EndTime = TimeSpan.FromHours(endHour),
                        SlotDurationMinutes = 30
                    });
                }

                context.Doctors.Add(doctor);
                await context.SaveChangesAsync();
            }
        }

        // 3) Sample patient
        if (await userManager.FindByEmailAsync("patient@clinic.com") is null)
        {
            var patientUser = new ApplicationUser
            {
                UserName = "patient@clinic.com",
                Email = "patient@clinic.com",
                EmailConfirmed = true,
                PhoneNumber = "01111111111"
            };

            var createResult = await userManager.CreateAsync(patientUser, Password);
            if (!createResult.Succeeded)
                throw new InvalidOperationException(
                    $"Seed patient failed: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");

            var roleResult = await userManager.AddToRoleAsync(patientUser, "Patient");
            if (!roleResult.Succeeded)
                throw new InvalidOperationException(
                    $"Seed patient role failed: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");

            context.Patients.Add(new Patient
            {
                FullName = "Test Patient",
                ApplicationUserId = patientUser.Id,
                DateOfBirth = new DateTime(1995, 1, 1)
            });

            await context.SaveChangesAsync();
        }

        // 4) Sample appointments (demo data)
        var anyDoctor = await context.Doctors.Include(d => d.WorkingHours).FirstOrDefaultAsync();
        var anyPatient = await context.Patients.FirstOrDefaultAsync();
        if (anyDoctor is not null && anyPatient is not null && !await context.Appointments.AnyAsync())
        {
            var nextSlot = GetNextSlot(anyDoctor);
            context.Appointments.Add(new Appointment
            {
                DoctorId = anyDoctor.Id,
                PatientId = anyPatient.Id,
                AppointmentDateTime = nextSlot,
                Status = AppointmentStatus.Pending
            });
            context.Appointments.Add(new Appointment
            {
                DoctorId = anyDoctor.Id,
                PatientId = anyPatient.Id,
                AppointmentDateTime = nextSlot.AddMinutes(30),
                Status = AppointmentStatus.Confirmed
            });
            await context.SaveChangesAsync();
        }
    }

    private static DateTime GetNextSlot(Doctor doctor)
    {
        var date = DateTime.Today.AddDays(1);
        for (int i = 0; i < 14; i++)
        {
            var d = date.AddDays(i);
            var wh = doctor.WorkingHours.FirstOrDefault(w => w.DayOfWeek == d.DayOfWeek);
            if (wh != null)
                return d.Add(wh.StartTime);
        }
        return DateTime.Today.AddDays(1).AddHours(10);
    }

    private static string ToEmail(string name)
    {
        var normalized = name
            .Replace("Dr. ", "")
            .Replace(" ", ".")
            .ToLowerInvariant();

        return $"{normalized}@clinic.com";
    }
}
