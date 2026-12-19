namespace ZabkaPurchaseAnalyzer.Core.Analytics;

/// <summary>
/// Provides date-range purchase queries formatted for human or agent consumption.
/// </summary>
public interface IPurchaseQueryService
{
    /// <summary>
    /// Returns receipts within the date range computed from <paramref name="period"/> and <paramref name="count"/>.
    /// </summary>
    string GetReceiptsByDateRange(string period, int count = 0);

    /// <summary>
    /// Returns total spend within the date range computed from <paramref name="period"/> and <paramref name="count"/>.
    /// </summary>
    string GetTotalSpendByDateRange(string period, int count = 0);

    /// <summary>
    /// Returns the most frequently purchased products within the date range computed from
    /// <paramref name="period"/> and <paramref name="count"/>.
    /// </summary>
    string GetMostPurchasedByDateRange(string period, int count = 0, int limit = 10);

    /// <summary>
    /// Executes an arbitrary SQL query against the SQLite database and returns results as a JSON array of objects.
    /// </summary>
    /// <param name="query">The SQL query to execute.</param>
    /// <returns>A JSON array of row objects, or an error message.</returns>
    string ExecuteQuery(string query);
}
