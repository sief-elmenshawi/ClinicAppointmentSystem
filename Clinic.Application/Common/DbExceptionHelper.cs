using System.Data.Common;
using Clinic.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Common;

public static class DbExceptionHelper
{
    public static bool IsRelationalProvider(IApplicationDbContext context)
        => context is DbContext db
           && db.Database.ProviderName is { } provider
           && !provider.Contains("InMemory", StringComparison.OrdinalIgnoreCase);

    // Check SQL Server unique constraint / index violation numbers (2601, 2627) without
    // coupling Clinic.Application directly to Microsoft.Data.SqlClient, with message fallbacks.
    public static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        for (Exception? inner = ex.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is DbException)
            {
                if (inner.GetType().Name == "SqlException"
                    && inner.GetType().GetProperty("Number")?.GetValue(inner) is int number
                    && number is 2601 or 2627)
                {
                    return true;
                }

                if (inner.GetType().Name == "PostgresException"
                    && inner.GetType().GetProperty("SqlState")?.GetValue(inner) is string sqlState
                    && sqlState == "23505")
                {
                    return true;
                }
            }

            if (inner.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || inner.Message.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
