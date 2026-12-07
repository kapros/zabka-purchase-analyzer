namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Extracts nutritional information from a nutrition table image.
/// </summary>
public interface IOcrService
{
    /// <summary>
    /// Extracts a nutrition record from the supplied image.
    /// </summary>
    /// <param name="imageStream">The stream containing the nutrition table image.</param>
    /// <returns>A result containing the extracted nutrition record or an OCR error.</returns>
    Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream);
}
