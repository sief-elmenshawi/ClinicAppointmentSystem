using Clinic.Application.Common;
using Clinic.Application.Features.Specializations.Commands.CreateSpecialization;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Clinic.Application.Tests;

public class CreateSpecializationCommandHandlerTests
{
    private static async Task<(TestApplicationDbContext Context, int DepartmentId)> CreateContextWithDepartmentAsync()
    {
        var options = new DbContextOptionsBuilder<TestApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var context = new TestApplicationDbContext(options);
        var dept = new Department { Name = "General Clinic" };
        context.Departments.Add(dept);
        await context.SaveChangesAsync();
        return (context, dept.Id);
    }

    [Fact]
    public async Task Handle_NewSpecialization_CreatesSuccessfully()
    {
        var (context, deptId) = await CreateContextWithDepartmentAsync();
        var cache = new Mock<ICacheService>();
        var handler = new CreateSpecializationCommandHandler(context, cache.Object);

        var result = await handler.Handle(new CreateSpecializationCommand("Neurology", deptId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var saved = await context.Specializations.SingleAsync();
        saved.DepartmentId.Should().Be(deptId);
        saved.Name.Should().Be("Neurology");
    }

    [Fact]
    public async Task Handle_MissingDepartment_ReturnsNotFound()
    {
        var (context, _) = await CreateContextWithDepartmentAsync();
        var cache = new Mock<ICacheService>();
        var handler = new CreateSpecializationCommandHandler(context, cache.Object);

        var result = await handler.Handle(new CreateSpecializationCommand("Neurology", 999), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task Handle_DuplicateSpecialization_ReturnsFailure()
    {
        var (context, deptId) = await CreateContextWithDepartmentAsync();
        var cache = new Mock<ICacheService>();
        var handler = new CreateSpecializationCommandHandler(context, cache.Object);

        await handler.Handle(new CreateSpecializationCommand("Cardiology", deptId), CancellationToken.None);
        var result = await handler.Handle(new CreateSpecializationCommand("cardiology", deptId), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.Conflict);
    }
}
