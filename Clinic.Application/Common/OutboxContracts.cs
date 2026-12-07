namespace Clinic.Application.Common;

public static class OutboxMessageTypes
{
    public const string AppointmentCreated = "AppointmentCreated";
    public const string AppointmentConfirmed = "AppointmentConfirmed";
    public const string AppointmentRescheduled = "AppointmentRescheduled";
    public const string SendDoctorSms = "SendDoctorSms";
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
    string PatientEmail,
    DateTime AppointmentDateTime);

public sealed record AppointmentRescheduledOutbox(
    int AppointmentId,
    int DoctorId,
    string PatientName,
    DateTime OldDateTime,
    DateTime NewDateTime);

public sealed record SendDoctorSmsOutbox(
    int DoctorId,
    int? AppointmentId,
    string PhoneNumber,
    string Message);
