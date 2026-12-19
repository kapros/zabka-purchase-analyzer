using Tesseract;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

/// <summary>
/// Extracts nutritional information from an image using the local Tesseract OCR engine.
/// Falls back gracefully when the Tesseract native libraries are not installed.
/// </summary>
public sealed class TesseractOcrService : IOcrService
{
    private readonly TesseractOcrOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="TesseractOcrService"/> class.
    /// </summary>
    /// <param name="options">Tesseract OCR options.</param>
    public TesseractOcrService(TesseractOcrOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <inheritdoc/>
    public Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream)
    {
        ArgumentNullException.ThrowIfNull(imageStream);

        try
        {
            return ExtractNutritionCoreAsync(imageStream);
        }
        catch (Exception ex)
        {
            return Task.FromResult(Result<NutritionRecord, OcrError>.Fail(
                new OcrError($"Tesseract OCR failed: {ex.Message}")));
        }
    }

    private async Task<Result<NutritionRecord, OcrError>> ExtractNutritionCoreAsync(Stream imageStream)
    {
        if (!imageStream.CanSeek)
        {
            var copy = new MemoryStream();
            await imageStream.CopyToAsync(copy);
            copy.Position = 0;
            imageStream = copy;
        }

        imageStream.Position = 0;

        using var engine = CreateEngine();
        using var pix = Pix.LoadFromMemory(ReadAllBytes(imageStream));
        using var page = engine.Process(pix);

        var text = page.GetText();
        if (string.IsNullOrWhiteSpace(text))
        {
            return Result<NutritionRecord, OcrError>.Fail(
                new OcrError("Tesseract OCR produced no text from the image."));
        }

        if (!NutritionRecordParser.TryParse(text, out var record))
        {
            return Result<NutritionRecord, OcrError>.Fail(
                new OcrError("Tesseract OCR produced text, but no nutrition values could be parsed."));
        }

        return Result<NutritionRecord, OcrError>.Success(record);
    }

    private TesseractEngine CreateEngine()
    {
        if (string.IsNullOrWhiteSpace(_options.DataPath))
        {
            throw new InvalidOperationException(
                "Tesseract data path is required. Set Ocr:Tesseract:DataPath to the tessdata folder.");
        }

        return new TesseractEngine(_options.DataPath, _options.Language, EngineMode.Default);
    }

    private static byte[] ReadAllBytes(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }
}
