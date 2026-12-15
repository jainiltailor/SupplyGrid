using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace SupplyGrid.Api.Database;

public static class DatabaseErrors
{
    // SQL Server error numbers for "duplicate key": 2601 for a unique index, 2627 for a unique constraint.
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int DuplicateKeyInUniqueConstraint = 2627;

    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: DuplicateKeyInUniqueIndex or DuplicateKeyInUniqueConstraint };
}
