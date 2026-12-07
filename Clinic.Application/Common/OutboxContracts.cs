namespace Clinic.Application.Common;

public static class OutboxMessageTypes
{
    public const string AppointmentCreated = "AppointmentCreated";
    public const string AppointmentConfirmed = "AppointmentConfirmed";
    public const string AppointmentRescheduled = "AppointmentRescheduled";
    public const string AppointmentCancelled = "AppointmentCancelled";
    public const string AppointmentReminder = "AppointmentReminder";
    public const string SendDoctorSms = "SendDoctorSms";
    public const string EmailVerification = "EmailVerification";
    public const string PasswordReset = "PasswordReset";
}

public sealed record AppointmentCreatedOutbox(
    int AppointmentId,
    int DoctorId,
    string PatientName,
    string PatientEmail,
    DateTime AppointmentDateTime);

public sealed record AppointmentConfirmedOutbox(
    int AppointmentId,
    string DoctorName,
    string PatientName,
    string? PatientEmail,
    DateTime AppointmentDateTime);

public sealed record AppointmentRescheduledOutbox(
    int AppointmentId,
    int DoctorId,
    string PatientName,
    DateTime OldDateTime,
    DateTime NewDateTime);

public sealed record AppointmentCancelledOutbox(
    int AppointmentId,
    int DoctorId,
    int PatientId,
    string DoctorName,
    string PatientName,
    string? PatientEmail,
    DateTime AppointmentDateTime,
    string Reason);

public sealed record AppointmentReminderOutbox(
    int AppointmentId,
    int DoctorId,
    int PatientId,
    string DoctorName,
    string PatientName,
    string? PatientEmail,
    DateTime AppointmentDateTime);

public sealed record SendDoctorSmsOutbox(
    int DoctorId,
    int? AppointmentId,
    string PhoneNumber,
    string Message);

public sealed record EmailVerificationOutbox(
    string UserId,
    string Email,
    string FullName,
    string Token);

public sealed record PasswordResetOutbox(
    string Email,
    string Token);
