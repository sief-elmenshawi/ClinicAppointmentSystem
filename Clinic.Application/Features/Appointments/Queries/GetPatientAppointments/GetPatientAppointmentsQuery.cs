using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Appointments.Queries.GetPatientAppointments;

public record GetPatientAppointmentsQuery(
    int PatientId,
    int PageNumber = 1,
    int PageSize = 20)
    : IRequest<Result<PagedResult<AppointmentDto>>>;
