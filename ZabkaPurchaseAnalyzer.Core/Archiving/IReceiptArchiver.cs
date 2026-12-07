namespace ZabkaPurchaseAnalyzer.Core.Archiving;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Archives raw eParagon JSON files using timestamp-based filenames.
/// </summary>
/// <remarks>
/// Files are stored without modification using a filename derived from the receipt's
/// sale timestamp (<c>zakSprzed</c>) converted to a Unix timestamp in Polish local time
/// (Europe/Warsaw). Archiving is idempotent: if a file with the same timestamp-based
/// name already exists, it is reused instead of being copied again.
/// </remarks>
public interface IReceiptArchiver
{
    /// <summary>
    /// Copies the source file into the receipt archive, using a filename derived from
    /// the sale timestamp.
    /// </summary>
    /// <param name="sourceFilePath">The path to the source eParagon JSON file.</param>
    /// <param name="saleTimestamp">The receipt sale timestamp (<c>zakSprzed</c>).</param>
    /// <returns>The archived receipt details, or a structured archive error.</returns>
    Result<ArchivedReceipt, ArchiveError> Archive(string sourceFilePath, DateTimeOffset saleTimestamp);

    /// <summary>
    /// Determines whether a receipt with the given sale timestamp is already archived.
    /// </summary>
    /// <param name="saleTimestamp">The receipt sale timestamp (<c>zakSprzed</c>).</param>
    /// <returns><c>true</c> if the archived file exists; otherwise <c>false</c>.</returns>
    bool Exists(DateTimeOffset saleTimestamp);

    /// <summary>
    /// Gets the full path the receipt with the given sale timestamp would be archived to.
    /// </summary>
    /// <param name="saleTimestamp">The receipt sale timestamp (<c>zakSprzed</c>).</param>
    /// <returns>The archive path for the receipt.</returns>
    string GetArchivePath(DateTimeOffset saleTimestamp);
}
