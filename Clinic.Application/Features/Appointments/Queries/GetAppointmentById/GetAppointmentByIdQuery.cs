using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Appointments.Queries.GetAppointmentById;

public record GetAppointmentByIdQuery(int Id) : IRequest<Result<AppointmentDto>>;
