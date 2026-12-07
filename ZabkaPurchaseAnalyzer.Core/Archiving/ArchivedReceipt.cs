namespace ZabkaPurchaseAnalyzer.Core.Archiving;

/// <summary>
/// Describes a receipt that has been archived.
/// </summary>
/// <param name="OriginalPath">The path to the original source file.</param>
/// <param name="ArchivedPath">The full path to the archived file.</param>
/// <param name="UnixTimestamp">The Unix timestamp used as the archive filename, expressed in Polish local time (Europe/Warsaw).</param>
public record ArchivedReceipt(
    string OriginalPath,
    string ArchivedPath,
    long UnixTimestamp
);
