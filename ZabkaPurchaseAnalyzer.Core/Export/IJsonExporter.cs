namespace ZabkaPurchaseAnalyzer.Core.Export;

using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Exports stored purchase and nutrition data to JSON files.
/// </summary>
public interface IJsonExporter
{
    /// <summary>
    /// Serialises all stored receipts, their line items, and discounts to a single JSON file.
    /// </summary>
    /// <param name="outputPath">
    /// The destination file path. When omitted, a default filename (including the export type and
    /// an ISO 8601 date stamp) is written to the current working directory.
    /// </param>
    /// <returns>A result containing the written file path or an export error.</returns>
    Result<string, ExportError> ExportReceipts(string? outputPath = null);

    /// <summary>
    /// Serialises all stored nutrition records to a single JSON file.
    /// </summary>
    /// <param name="outputPath">
    /// The destination file path. When omitted, a default filename (including the export type and
    /// an ISO 8601 date stamp) is written to the current working directory.
    /// </param>
    /// <returns>A result containing the written file path or an export error.</returns>
    Result<string, ExportError> ExportNutrition(string? outputPath = null);
}
