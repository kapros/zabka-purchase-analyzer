namespace ZabkaPurchaseAnalyzer.Core.Scraping;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Persistent storage for scraper state values, keyed by name in the <c>scraper_state</c> table.
/// </summary>
public interface IScraperStateStore
{
    /// <summary>
    /// Reads the last pulled receipt timestamp.
    /// </summary>
    /// <returns>A result containing the timestamp, or <c>null</c> when none has been recorded, or a database error.</returns>
    Result<DateTimeOffset?, DatabaseError> GetLastPulledTimestamp();

    /// <summary>
    /// Persists the last pulled receipt timestamp.
    /// </summary>
    /// <param name="timestamp">The timestamp to persist.</param>
    /// <returns>A result indicating success or a database error.</returns>
    Result<Unit, DatabaseError> SetLastPulledTimestamp(DateTimeOffset timestamp);
}
