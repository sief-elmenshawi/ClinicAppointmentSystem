using Clinic.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace Clinic.Application.Common;

public static class IdentityAccountHelper
{
    public static async Task<Result<int>> ProvisionUserWithProfileAsync<TEntity>(
        IApplicationDbContext context,
        IIdentityService identityService,
        ILogger logger,
        string email,
        string password,
        string role,
        string failureFallbackMessage,
        Func<string, TEntity> createEntity,
        Func<TEntity, int> getId,
        CancellationToken cancellationToken) where TEntity : class
    {
        var (succeeded, userId, error) = await identityService.CreateUserAsync(email, password, role);

        if (!succeeded || string.IsNullOrWhiteSpace(userId))
            return Result<int>.Failure(error ?? failureFallbackMessage);

        var entity = createEntity(userId);
        context.ChangeTracker.Context.Set<TEntity>().Add(entity);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to persist {Entity} for identity user {UserId}. Rolling back identity user.",
                typeof(TEntity).Name, userId);
            try
            {
                await identityService.DeleteUserAsync(userId);
            }
            catch (Exception rollbackEx)
            {
                logger.LogError(rollbackEx, "Failed to rollback identity user {UserId} after {Entity} failure.",
                    userId, typeof(TEntity).Name);
            }
            throw;
        }

        return Result<int>.Success(getId(entity));
    }
}
