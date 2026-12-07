namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Stub OCR service used in the MVP.
/// </summary>
/// <remarks>
/// OCR integration is deferred to a later iteration; every call returns a
/// not-implemented error so callers fall back to manual entry.
/// </remarks>
public sealed class NullOcrService : IOcrService
{
    /// <inheritdoc/>
    public Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream)
        => Task.FromResult(Result<NutritionRecord, OcrError>.Fail(
            new OcrError("OCR extraction is not implemented. Enter nutrition data manually.")));
}
