namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred during OCR processing.
/// </summary>
/// <param name="Description">A description of the OCR error.</param>
public record OcrError(
    string Description
);
