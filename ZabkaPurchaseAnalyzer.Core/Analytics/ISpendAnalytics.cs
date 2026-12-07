namespace ZabkaPurchaseAnalyzer.Core.Analytics;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Provides spend aggregation queries grouped by calendar month or ISO calendar week.
/// </summary>
public interface ISpendAnalytics
{
    /// <summary>
    /// Returns the total gross spend and transaction count for each calendar month present in the database.
    /// </summary>
    /// <param name="from">The optional start date (inclusive) used to filter receipts.</param>
    /// <param name="to">The optional end date (inclusive) used to filter receipts.</param>
    /// <returns>A result containing the monthly aggregates ordered chronologically, or a database error.</returns>
    Result<IReadOnlyList<PeriodSpend>, DatabaseError> GetMonthlySpend(DateTimeOffset? from = null, DateTimeOffset? to = null);

    /// <summary>
    /// Returns the total gross spend and transaction count for each ISO calendar week present in the database.
    /// </summary>
    /// <param name="from">The optional start date (inclusive) used to filter receipts.</param>
    /// <param name="to">The optional end date (inclusive) used to filter receipts.</param>
    /// <returns>A result containing the weekly aggregates ordered chronologically, or a database error.</returns>
    Result<IReadOnlyList<PeriodSpend>, DatabaseError> GetWeeklySpend(DateTimeOffset? from = null, DateTimeOffset? to = null);
}
