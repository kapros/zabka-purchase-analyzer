namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

/// <summary>
/// Configuration for the OCR service used to extract nutritional information from images.
/// </summary>
public sealed class OcrOptions
{
    /// <summary>
    /// OCR provider to use: "ai", "tesseract", or "none" (stub).
    /// </summary>
    public string Provider { get; set; } = "none";

    /// <summary>
    /// AI vision provider settings (used when <see cref=\"Provider\"/> is "ai").
    /// </summary>
    public AiOcrOptions Ai { get; set; } = new();

    /// <summary>
    /// Tesseract OCR settings (used when <see cref=\"Provider\"/> is "tesseract").
    /// </summary>
    public TesseractOcrOptions Tesseract { get; set; } = new();
}

/// <summary>
/// Settings for the AI vision OCR provider.
/// </summary>
public sealed class AiOcrOptions
{
    /// <summary>
    /// OpenAI-compatible endpoint URL (e.g. https://api.openai.com/v1 or a local Ollama endpoint).
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// API key for the AI endpoint.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Vision-capable model name (e.g. gpt-4o, gpt-4o-mini, llava).
    /// </summary>
    public string? Model { get; set; }
}

/// <summary>
/// Settings for the Tesseract local OCR provider.
/// </summary>
public sealed class TesseractOcrOptions
{
    /// <summary>
    /// Tesseract language code (default: eng).
    /// </summary>
    public string Language { get; set; } = "eng";

    /// <summary>
    /// Optional path to the Tesseract tessdata directory. When null, the default
    /// Tesseract installation path is used.
    /// </summary>
    public string? DataPath { get; set; }
}