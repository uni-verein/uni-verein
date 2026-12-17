using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UniVerein.DAL.Identity;

internal static class UniqueViolation
{
    public static bool IsCauseOf(DbUpdateException exception)
    {
        return exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
    }
}
