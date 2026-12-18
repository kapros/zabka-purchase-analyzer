namespace ZabkaPurchaseAnalyzer.Core.Scraping;

using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// SQLite-backed implementation of <see cref="IScraperStateStore"/> using the <c>scraper_state</c> table.
/// </summary>
/// <remarks>
/// The last pulled timestamp is stored as a Unix timestamp (seconds) under the
/// <c>last_pulled_timestamp</c> key, matching the default value seeded by the schema.
/// </remarks>
public sealed class ScraperStateStore : IScraperStateStore
{
    private const string LastPulledTimestampKey = "last_pulled_timestamp";

    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScraperStateStore"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    public ScraperStateStore(string connectionString)
    {
        _connectionString = SqliteConnectionHelpers.NormalizeConnectionString(connectionString, ensureDirectory: true);
    }

    /// <inheritdoc/>
    public Result<DateTimeOffset?, DatabaseError> GetLastPulledTimestamp()
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT value FROM scraper_state WHERE key = @key";
            command.Parameters.AddWithValue("@key", LastPulledTimestampKey);

            var value = command.ExecuteScalar()?.ToString();

            if (string.IsNullOrWhiteSpace(value)
                || !long.TryParse(value, out var unixSeconds)
                || unixSeconds <= 0)
            {
                return Result<DateTimeOffset?, DatabaseError>.Success(null);
            }

            return Result<DateTimeOffset?, DatabaseError>.Success(DateTimeOffset.FromUnixTimeSeconds(unixSeconds));
        }
        catch (Exception ex)
        {
            return Result<DateTimeOffset?, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error reading last pulled timestamp: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }

    /// <inheritdoc/>
    public Result<Unit, DatabaseError> SetLastPulledTimestamp(DateTimeOffset timestamp)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO scraper_state (key, value)
                VALUES (@key, @value)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value";

            command.Parameters.AddWithValue("@key", LastPulledTimestampKey);
            command.Parameters.AddWithValue("@value", timestamp.ToUnixTimeSeconds().ToString());

            command.ExecuteNonQuery();

            return Result<Unit, DatabaseError>.Success(Unit.Default);
        }
        catch (Exception ex)
        {
            return Result<Unit, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error writing last pulled timestamp: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }
}
