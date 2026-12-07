using System.Diagnostics.Metrics;

namespace Clinic.Application.Common;

public static class ClinicMetrics
{
    public static readonly Meter Meter = new("Clinic.API", "1.0.0");

    public static readonly Counter<long> AppointmentsBooked =
        Meter.CreateCounter<long>("clinic.appointments.booked");

    public static readonly Counter<long> AppointmentsCancelled =
        Meter.CreateCounter<long>("clinic.appointments.cancelled");

    public static readonly Counter<long> OutboxMessagesProcessed =
        Meter.CreateCounter<long>("clinic.outbox.processed");

    public static readonly Counter<long> OutboxMessagesFailed =
        Meter.CreateCounter<long>("clinic.outbox.failed");
}
