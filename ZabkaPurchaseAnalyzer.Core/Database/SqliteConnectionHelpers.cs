using Microsoft.Data.Sqlite;

namespace ZabkaPurchaseAnalyzer.Core.Database;

/// <summary>
/// Shared SQLite connection string normalization and timestamp filter helpers.
/// </summary>
internal static class SqliteConnectionHelpers
{
    /// <summary>
    /// Normalizes a SQLite connection string to an absolute path with <c>Mode=ReadWriteCreate;Cache=Shared</c>.
    /// </summary>
    public static string NormalizeConnectionString(string connectionString, bool ensureDirectory = false)
    {
        ArgumentNullException.ThrowIfNull(connectionString);

        var builder = new SqliteConnectionStringBuilder(connectionString);
        var fullPath = Path.GetFullPath(builder.DataSource);

        if (ensureDirectory)
        {
            try
            {
                var directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }
            catch (IOException)
            {
                // Directory creation failure will surface on SqliteConnection.Open().
            }
            catch (UnauthorizedAccessException)
            {
                // Access error will surface on SqliteConnection.Open().
            }
        }

        return $"Data Source={fullPath};Mode=ReadWriteCreate;Cache=Shared";
    }

    /// <summary>
    /// Builds an optional <c>WHERE</c> clause for an inclusive ISO-8601 timestamp range and binds
    /// <c>@from</c> / <c>@to</c> parameters onto <paramref name="command"/>.
    /// </summary>
    public static string BuildTimestampRangeWhereClause(
        SqliteCommand command,
        string columnExpression,
        DateTimeOffset? from,
        DateTimeOffset? to)
    {
        if (from.HasValue && to.HasValue)
        {
            command.Parameters.AddWithValue("@from", from.Value.ToString("O"));
            command.Parameters.AddWithValue("@to", to.Value.ToString("O"));
            return $" WHERE {columnExpression} >= @from AND {columnExpression} <= @to";
        }

        if (from.HasValue)
        {
            command.Parameters.AddWithValue("@from", from.Value.ToString("O"));
            return $" WHERE {columnExpression} >= @from";
        }

        if (to.HasValue)
        {
            command.Parameters.AddWithValue("@to", to.Value.ToString("O"));
            return $" WHERE {columnExpression} <= @to";
        }

        return string.Empty;
    }
}
