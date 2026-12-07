using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;

namespace Clinic.Application.Features.Auth.Commands.Login;

public class LoginCommandHandler : IRequestHandler<LoginCommand, Result<AuthResultDto>>
{
    private readonly IIdentityService _identityService;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IApplicationDbContext _context;
    private readonly IClinicClock _clock;

    public LoginCommandHandler(
        IIdentityService identityService,
        IJwtTokenGenerator jwtTokenGenerator,
        IApplicationDbContext context,
        IClinicClock clock)
    {
        _identityService = identityService;
        _jwtTokenGenerator = jwtTokenGenerator;
        _context = context;
        _clock = clock;
    }

    public async Task<Result<AuthResultDto>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var (succeeded, userId, roles, error) = await _identityService.ValidateCredentialsAsync(
            request.Email, request.Password);

        if (!succeeded || string.IsNullOrWhiteSpace(userId))
            return Result<AuthResultDto>.Failure(error ?? AppMessages.LoginFailed, ErrorType.Unauthorized);

        var securityStamp = await _identityService.GetSecurityStampAsync(userId!);
        var accessToken = _jwtTokenGenerator.GenerateToken(
            userId!, request.Email, roles ?? Array.Empty<string>(), securityStamp);
        var refreshToken = _jwtTokenGenerator.GenerateRefreshToken();

        _context.RefreshTokens.Add(new Domain.Entities.RefreshToken
        {
            Token = RefreshTokenHasher.Hash(refreshToken),
            UserId = userId!,
            ExpiresAt = _clock.UtcNow.AddDays(7)
        });

        await _context.SaveChangesAsync(cancellationToken);

        return Result<AuthResultDto>.Success(new AuthResultDto(accessToken, refreshToken));
    }
}
