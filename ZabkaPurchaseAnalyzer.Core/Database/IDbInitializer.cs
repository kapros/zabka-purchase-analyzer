namespace ZabkaPurchaseAnalyzer.Core.Database;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Interface for initializing the database schema.
/// </summary>
public interface IDbInitializer
{
    /// <summary>
    /// Initializes the database by creating all required tables and indexes if they do not already exist.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    /// <returns>A result indicating success or a database error.</returns>
    Result<Unit, DatabaseError> Initialize(string connectionString);
}
