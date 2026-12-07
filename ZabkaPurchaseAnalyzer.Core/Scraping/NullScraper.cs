namespace ZabkaPurchaseAnalyzer.Core.Scraping;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Stub scraper used in the MVP.
/// </summary>
/// <remarks>
/// Downloading receipts from Żappka requires a Playwright implementation that is
/// deferred to a separate analysis. This stub performs no download and reports an
/// empty sync result, while still persisting the last pulled timestamp through the
/// supplied <see cref="IScraperStateStore"/>.
/// </remarks>
public sealed class NullScraper : IScraper
{
    private readonly IScraperStateStore _stateStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="NullScraper"/> class.
    /// </summary>
    /// <param name="stateStore">The persistent store used for the last pulled timestamp.</param>
    public NullScraper(IScraperStateStore stateStore)
    {
        ArgumentNullException.ThrowIfNull(stateStore);

        _stateStore = stateStore;
    }

    /// <inheritdoc/>
    public Task<Result<SyncResult, ScraperError>> SyncAsync()
        => Task.FromResult(Result<SyncResult, ScraperError>.Success(
            new SyncResult(Array.Empty<string>(), 0)));

    /// <inheritdoc/>
    public DateTimeOffset? GetLastPulledTimestamp()
    {
        var result = _stateStore.GetLastPulledTimestamp();
        return result.IsOk ? result.Ok : null;
    }

    /// <inheritdoc/>
    public void SetLastPulledTimestamp(DateTimeOffset timestamp)
        => _stateStore.SetLastPulledTimestamp(timestamp);
}
