namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred while archiving a document.
/// </summary>
/// <param name="Description">A description of the archiving error.</param>
public record ArchiveError(
    string Description
);
