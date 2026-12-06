namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred during data export.
/// </summary>
/// <param name="Description">A description of the export error.</param>
public record ExportError(
    string Description
);
