namespace ZabkaPurchaseAnalyzer.Core.Analytics;

using System.Globalization;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Implements spend aggregation queries against the SQLite database.
/// </summary>
public sealed class SpendAnalytics : ISpendAnalytics
{
    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpendAnalytics"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    public SpendAnalytics(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);

        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dbPath = Path.GetFullPath(builder.DataSource);

        _connectionString = $"Data Source={dbPath};Mode=ReadWriteCreate;Cache=Shared";
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<PeriodSpend>, DatabaseError> GetMonthlySpend(DateTimeOffset? from = null, DateTimeOffset? to = null)
        => Aggregate(from, to, static timestamp => (timestamp.Year, timestamp.Month));

    /// <inheritdoc/>
    public Result<IReadOnlyList<PeriodSpend>, DatabaseError> GetWeeklySpend(DateTimeOffset? from = null, DateTimeOffset? to = null)
        => Aggregate(from, to, static timestamp =>
        {
            var local = timestamp.DateTime;
            return (ISOWeek.GetYear(local), ISOWeek.GetWeekOfYear(local));
        });

    private Result<IReadOnlyList<PeriodSpend>, DatabaseError> Aggregate(
        DateTimeOffset? from,
        DateTimeOffset? to,
        Func<DateTimeOffset, (int Year, int Period)> periodSelector)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            var sql = "SELECT sale_timestamp, total_grosz FROM receipts";

            if (from.HasValue && to.HasValue)
            {
                sql += " WHERE sale_timestamp >= @from AND sale_timestamp <= @to";
                command.Parameters.AddWithValue("@from", from.Value.ToString("O"));
                command.Parameters.AddWithValue("@to", to.Value.ToString("O"));
            }
            else if (from.HasValue)
            {
                sql += " WHERE sale_timestamp >= @from";
                command.Parameters.AddWithValue("@from", from.Value.ToString("O"));
            }
            else if (to.HasValue)
            {
                sql += " WHERE sale_timestamp <= @to";
                command.Parameters.AddWithValue("@to", to.Value.ToString("O"));
            }

            command.CommandText = sql;

            var groups = new Dictionary<(int Year, int Period), (long TotalGrosz, int TransactionCount)>();

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var timestamp = DateTimeOffset.Parse(
                    reader["sale_timestamp"]!.ToString()!,
                    CultureInfo.InvariantCulture);
                var totalGrosz = Convert.ToInt64(reader["total_grosz"]!);
                var key = periodSelector(timestamp);

                if (groups.TryGetValue(key, out var aggregate))
                {
                    groups[key] = (aggregate.TotalGrosz + totalGrosz, aggregate.TransactionCount + 1);
                }
                else
                {
                    groups[key] = (totalGrosz, 1);
                }
            }

            var periods = groups
                .OrderBy(group => group.Key.Year)
                .ThenBy(group => group.Key.Period)
                .Select(group => new PeriodSpend(
                    Year: group.Key.Year,
                    PeriodNumber: group.Key.Period,
                    TotalGrosz: (int)group.Value.TotalGrosz,
                    TransactionCount: group.Value.TransactionCount))
                .ToList();

            return Result<IReadOnlyList<PeriodSpend>, DatabaseError>.Success(periods);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<PeriodSpend>, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error computing spend analytics: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }
}
