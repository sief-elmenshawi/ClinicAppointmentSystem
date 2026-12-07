using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Clinics.Queries.GetClinicDay;

public class GetClinicDayQueryHandler : IRequestHandler<GetClinicDayQuery, Result<List<ClinicDayDto>>>
{
    private readonly IApplicationDbContext _context;
    private readonly DoctorDayService _doctorDayService;

    public GetClinicDayQueryHandler(
        IApplicationDbContext context, DoctorDayService doctorDayService)
    {
        _context = context;
        _doctorDayService = doctorDayService;
    }

    public async Task<Result<List<ClinicDayDto>>> Handle(
        GetClinicDayQuery request, CancellationToken cancellationToken)
    {
        var departments = await _context.Departments
            .AsNoTracking()
            .Where(d => request.ClinicId == null || d.Id == request.ClinicId)
            .OrderBy(d => d.Id)
            .Select(d => new { d.Id, d.Name })
            .ToListAsync(cancellationToken);

        if (departments.Count == 0)
            return Result<List<ClinicDayDto>>.Success(new List<ClinicDayDto>());

        var doctorsQuery = _context.Doctors
            .AsNoTracking()
            .Include(d => d.Specialization)
            .AsQueryable();

        if (request.ClinicId is int clinicId)
            doctorsQuery = doctorsQuery.Where(d => d.Specialization.DepartmentId == clinicId);

        if (request.SpecializationId is int specId)
            doctorsQuery = doctorsQuery.Where(d => d.SpecializationId == specId);

        var doctors = await doctorsQuery
            .OrderBy(d => d.FullName)
            .ToListAsync(cancellationToken);

        if (doctors.Count == 0)
            return Result<List<ClinicDayDto>>.Success(new List<ClinicDayDto>());

        var doctorsByDeptId = doctors
            .GroupBy(d => d.Specialization.DepartmentId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var statuses = await _doctorDayService.ComputeAsync(doctors, request.Date, cancellationToken);
        var statusByDoctorId = statuses.ToDictionary(s => s.DoctorId);

        var result = departments
            .Where(dept => doctorsByDeptId.ContainsKey(dept.Id))
            .Select(dept => new ClinicDayDto(
                dept.Id,
                dept.Name,
                doctorsByDeptId[dept.Id]
                    .Select(d => statusByDoctorId.TryGetValue(d.Id, out var status) ? status : null)
                    .Where(s => s is not null)
                    .ToList()!))
            .ToList();

        return Result<List<ClinicDayDto>>.Success(result);
    }
}
