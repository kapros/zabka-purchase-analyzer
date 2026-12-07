namespace ZabkaPurchaseAnalyzer.Core.Scraping;

/// <summary>
/// Summary of a completed scrape, listing the files obtained during the sync.
/// </summary>
/// <param name="DownloadedFilePaths">The local paths of the eParagon files downloaded during the sync.</param>
/// <param name="NewReceiptsCount">The number of new receipts obtained during the sync.</param>
public record SyncResult(
    IReadOnlyList<string> DownloadedFilePaths,
    int NewReceiptsCount
);
