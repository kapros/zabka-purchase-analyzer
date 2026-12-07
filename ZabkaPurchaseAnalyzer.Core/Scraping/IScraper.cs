namespace ZabkaPurchaseAnalyzer.Core.Scraping;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Boundary for automating receipt download from the Żappka account.
/// </summary>
/// <remarks>
/// The Playwright-based implementation requires a separate detailed analysis and is
/// intentionally kept behind this interface in the MVP. Callers depend only on the
/// contract defined here.
/// </remarks>
public interface IScraper
{
    /// <summary>
    /// Synchronises receipts from Żappka, downloading any new eParagon JSON files.
    /// </summary>
    /// <returns>A result containing the sync outcome or a scraper error.</returns>
    Task<Result<SyncResult, ScraperError>> SyncAsync();

    /// <summary>
    /// Gets the timestamp of the most recently pulled receipt.
    /// </summary>
    /// <returns>The last pulled timestamp, or <c>null</c> when no receipt has been pulled yet.</returns>
    DateTimeOffset? GetLastPulledTimestamp();

    /// <summary>
    /// Persists the timestamp of the most recently pulled receipt.
    /// </summary>
    /// <param name="timestamp">The timestamp of the most recently pulled receipt.</param>
    void SetLastPulledTimestamp(DateTimeOffset timestamp);
}
