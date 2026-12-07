namespace Clinic.Application.Common;

public static class CacheKeys
{
    public const string ClinicsAll = "clinics:all";
    public const string SpecializationsPrefix = "specializations:";
    public const string DoctorsBySpecPrefix = "doctors:spec:";
    public const string DoctorRatingsPrefix = "doctor:ratings:";
    public const string AvailableSlotsPrefix = "doctor:slots:";
    public const string UserSecurityStampPrefix = "auth:sstamp:";

    public static string Specializations(int page, int size) => $"{SpecializationsPrefix}{page}:{size}";
    public static string DoctorsBySpecialization(int specializationId, int page, int size)
        => $"{DoctorsBySpecPrefix}{specializationId}:{page}:{size}";
    public static string DoctorRatings(int doctorId) => $"{DoctorRatingsPrefix}{doctorId}";
    public static string AvailableSlots(int doctorId, DateOnly date) => $"{AvailableSlotsPrefix}{doctorId}:{date:yyyy-MM-dd}";
    public static string UserSecurityStamp(string userId) => $"{UserSecurityStampPrefix}{userId}";
}
