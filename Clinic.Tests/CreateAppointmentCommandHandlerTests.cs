using Clinic.Application.Common;
using Clinic.Application.Features.Appointments.Commands.CreateAppointment;
using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using Clinic.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Clinic.Application.Tests;

public class CreateAppointmentCommandHandlerTests
{
    private readonly TestApplicationDbContext _context;
    private readonly Mock<IIdentityService> _identityServiceMock;
    private readonly Mock<ICurrentUserService> _currentUserServiceMock;
    private readonly Mock<ICacheService> _cacheMock;
    private readonly CreateAppointmentCommandHandler _handler;

    public CreateAppointmentCommandHandlerTests()
    {
        var options = new DbContextOptionsBuilder<TestApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _context = new TestApplicationDbContext(options);
        _identityServiceMock = new Mock<IIdentityService>();
        _currentUserServiceMock = new Mock<ICurrentUserService>();
        _cacheMock = new Mock<ICacheService>();
        _currentUserServiceMock.Setup(s => s.UserId).Returns("pat-1");
        _currentUserServiceMock.Setup(s => s.IsInRole(It.IsAny<string>())).Returns(false);

        _handler = new CreateAppointmentCommandHandler(
            _context,
            _identityServiceMock.Object,
            _currentUserServiceMock.Object,
            NullLogger<CreateAppointmentCommandHandler>.Instance,
            _cacheMock.Object);

        SeedBasicData();
    }

    private void SeedBasicData()
    {
        _context.Doctors.Add(new Doctor { Id = 1, FullName = "Dr. Test", ApplicationUserId = "doc-1", SpecializationId = 1, ConsultationFee = 100 });
        _context.Patients.Add(new Patient { Id = 1, FullName = "Patient Test", ApplicationUserId = "pat-1", DateOfBirth = new DateTime(1990, 1, 1) });
        _context.DoctorWorkingHours.Add(new DoctorWorkingHour
        {
            DoctorId = 1,
            DayOfWeek = DayOfWeek.Saturday,
            StartTime = new TimeSpan(10, 0, 0),
            EndTime = new TimeSpan(14, 0, 0),
            SlotDurationMinutes = 30
        });
        _context.SaveChanges();

        _identityServiceMock
            .Setup(s => s.GetUserEmailAsync("pat-1"))
            .ReturnsAsync("patient@test.com");
    }

    private static DateTime NextSaturdayAt(int hour, int minute = 0)
    {
        var today = DateTime.Now.Date;
        var daysUntilSaturday = ((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7;
        daysUntilSaturday = daysUntilSaturday == 0 ? 7 : daysUntilSaturday;
        return today.AddDays(daysUntilSaturday).AddHours(hour).AddMinutes(minute);
    }

    [Fact]
    public async Task Handle_ValidRequest_CreatesAppointmentSuccessfully()
    {
        var command = new CreateAppointmentCommand
        {
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10)
        };

        var result = await _handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeGreaterThan(0);

        var savedAppointment = await _context.Appointments.FindAsync(result.Value);
        savedAppointment.Should().NotBeNull();
        savedAppointment!.Status.Should().Be(AppointmentStatus.Pending);
        _context.OutboxMessages.Count().Should().Be(1);
    }

    [Fact]
    public async Task Handle_DoctorNotFound_ReturnsFailure()
    {
        var command = new CreateAppointmentCommand
        {
            DoctorId = 999,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10)
        };

        var result = await _handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task Handle_PatientNotFound_ReturnsFailure()
    {
        var command = new CreateAppointmentCommand
        {
            DoctorId = 1,
            PatientId = 999,
            AppointmentDateTime = NextSaturdayAt(10)
        };

        var result = await _handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task Handle_OutsideWorkingHours_ReturnsFailure()
    {
        var command = new CreateAppointmentCommand
        {
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(8)
        };

        var result = await _handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_InvalidSlotAlignment_ReturnsFailure()
    {
        var command = new CreateAppointmentCommand
        {
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(10, 15)
        };

        var result = await _handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_SlotAlreadyBooked_ReturnsFailure()
    {
        var dateTime = NextSaturdayAt(11);
        var firstCommand = new CreateAppointmentCommand { DoctorId = 1, PatientId = 1, AppointmentDateTime = dateTime };
        await _handler.Handle(firstCommand, CancellationToken.None);

        var secondCommand = new CreateAppointmentCommand { DoctorId = 1, PatientId = 1, AppointmentDateTime = dateTime };
        var result = await _handler.Handle(secondCommand, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorType.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public async Task Handle_SuccessfulBooking_EnqueuesOutboxMessage()
    {
        var command = new CreateAppointmentCommand
        {
            DoctorId = 1,
            PatientId = 1,
            AppointmentDateTime = NextSaturdayAt(12)
        };

        await _handler.Handle(command, CancellationToken.None);

        _context.OutboxMessages.Should().ContainSingle(m => m.Type == OutboxMessageTypes.AppointmentCreated && m.ProcessedOnUtc == null);
    }
}
