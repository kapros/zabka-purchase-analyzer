namespace ZabkaPurchaseAnalyzer.Core.Archiving;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Default <see cref="IReceiptArchiver"/> implementation that stores receipts on the local file system.
/// </summary>
/// <remarks>
/// The archive folder is created automatically if it does not exist. Files are copied byte-for-byte
/// without modification and named after the sale timestamp's Unix value in Polish local time.
/// </remarks>
public sealed class ReceiptArchiver : IReceiptArchiver
{
    private const string ArchiveFileExtension = ".json";

    private readonly string _archiveFolderPath;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReceiptArchiver"/> class.
    /// </summary>
    /// <param name="archiveFolderPath">The folder in which receipts are archived.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="archiveFolderPath"/> is empty.</exception>
    public ReceiptArchiver(string archiveFolderPath)
    {
        if (string.IsNullOrWhiteSpace(archiveFolderPath))
        {
            throw new ArgumentException("Archive folder path must not be empty.", nameof(archiveFolderPath));
        }

        _archiveFolderPath = Path.GetFullPath(archiveFolderPath);
        Directory.CreateDirectory(_archiveFolderPath);
    }

    /// <summary>
    /// Gets the full path to the archive folder.
    /// </summary>
    public string ArchiveFolderPath => _archiveFolderPath;

    /// <inheritdoc/>
    public Result<ArchivedReceipt, ArchiveError> Archive(string sourceFilePath, DateTimeOffset saleTimestamp)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath))
        {
            return Fail("Source file path must not be empty.");
        }

        if (!File.Exists(sourceFilePath))
        {
            return Fail($"Source file not found: {sourceFilePath}");
        }

        var unixTimestamp = WarsawTime.ToUnixTimestamp(saleTimestamp);
        var archivedPath = GetArchivePath(unixTimestamp);

        // A receipt with the same timestamp is already archived: reuse it without copying.
        if (File.Exists(archivedPath))
        {
            return Result<ArchivedReceipt, ArchiveError>.Success(
                new ArchivedReceipt(sourceFilePath, archivedPath, unixTimestamp));
        }

        try
        {
            Directory.CreateDirectory(_archiveFolderPath);
            File.Copy(sourceFilePath, archivedPath, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail($"Failed to archive '{sourceFilePath}': {ex.Message}");
        }

        return Result<ArchivedReceipt, ArchiveError>.Success(
            new ArchivedReceipt(sourceFilePath, archivedPath, unixTimestamp));
    }

    /// <inheritdoc/>
    public bool Exists(DateTimeOffset saleTimestamp) => File.Exists(GetArchivePath(saleTimestamp));

    /// <inheritdoc/>
    public string GetArchivePath(DateTimeOffset saleTimestamp) =>
        GetArchivePath(WarsawTime.ToUnixTimestamp(saleTimestamp));

    private string GetArchivePath(long unixTimestamp) =>
        Path.Combine(_archiveFolderPath, $"{unixTimestamp}{ArchiveFileExtension}");

    private static Result<ArchivedReceipt, ArchiveError> Fail(string description) =>
        Result<ArchivedReceipt, ArchiveError>.Fail(new ArchiveError(description));
}
