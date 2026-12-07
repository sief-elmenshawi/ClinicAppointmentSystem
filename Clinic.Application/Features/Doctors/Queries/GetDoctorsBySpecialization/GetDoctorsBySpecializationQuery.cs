using Clinic.Application.Common;
using MediatR;

namespace Clinic.Application.Features.Doctors.Queries.GetDoctorsBySpecialization;

public record GetDoctorsBySpecializationQuery(
    int SpecializationId,
    int PageNumber = 1,
    int PageSize = 20) : IRequest<Result<PagedResult<DoctorDto>>>;
