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
}
