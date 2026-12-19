using System.ClientModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

/// <summary>
/// Extracts nutritional information from an image using an AI vision-capable chat client
/// (OpenAI-compatible endpoint or local Ollama).
/// </summary>
public sealed class AiOcrService : IOcrService
{
    private const string SystemPrompt = """
You are a nutrition-label extraction assistant. The user will provide an image of a nutrition facts table (typically "per 100 g/ml").

Extract the following fields and return them as a single JSON object with no surrounding text, markdown, or explanation:
{
  "productName": "string or null",
  "energyKcal": number or null,
  "proteinGrams": number or null,
  "fatGrams": number or null,
  "carbohydratesGrams": number or null,
  "saltGrams": number or null
}

Rules:
- energyKcal is energy in kcal per 100 g/ml. If only kJ is given, convert (1 kcal = 4.184 kJ) and round to the nearest integer.
- All mass values are in grams per 100 g/ml.
- If a field is not visible, use null.
- Return ONLY the JSON object.
""";

    private readonly IChatClient _chatClient;
    private readonly AiOcrOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="AiOcrService"/> class.
    /// </summary>
    /// <param name="chatClient">A configured vision-capable chat client.</param>
    /// <param name="options">AI OCR options.</param>
    public AiOcrService(IChatClient chatClient, AiOcrOptions options)
    {
        ArgumentNullException.ThrowIfNull(chatClient);
        ArgumentNullException.ThrowIfNull(options);

        _chatClient = chatClient;
        _options = options;
    }

    /// <inheritdoc/>
    public async Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream)
    {
        ArgumentNullException.ThrowIfNull(imageStream);

        if (!imageStream.CanSeek)
        {
            var copy = new MemoryStream();
            await imageStream.CopyToAsync(copy);
            copy.Position = 0;
            imageStream = copy;
        }

        imageStream.Position = 0;
        var imageBytes = await ReadAllBytesAsync(imageStream);
        var mediaType = DetectMediaType(imageBytes);
        var base64 = Convert.ToBase64String(imageBytes);
        var imageDataUri = $"data:{mediaType};base64,{base64}";

        var messages = new List<ChatMessage>
        {
            new ChatMessage(ChatRole.System, SystemPrompt),
            new ChatMessage(ChatRole.User, $"{imageDataUri}\n\nExtract the nutrition table from this image and return it as JSON.")
        };

        try
        {
            var response = await _chatClient.GetResponseAsync(messages);
            var text = response.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(text))
            {
                return Result<NutritionRecord, OcrError>.Fail(
                    new OcrError("AI OCR returned an empty response."));
            }

            var json = ExtractJson(text);
            var record = MapJsonToRecord(json);
            return record is { } r
                ? Result<NutritionRecord, OcrError>.Success(r)
                : Result<NutritionRecord, OcrError>.Fail(
                    new OcrError("AI OCR response did not contain usable nutrition data."));
        }
        catch (Exception ex)
        {
            return Result<NutritionRecord, OcrError>.Fail(
                new OcrError($"AI OCR request failed: {ex.Message}"));
        }
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    private static string DetectMediaType(byte[] data)
    {
        if (data.Length >= 4 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
        {
            return "image/png";
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (data.Length >= 4 && data[0] == 0x25 && data[1] == 0x50 && data[2] == 0x44 && data[3] == 0x46)
        {
            return "application/pdf";
        }

        return "application/octet-stream";
    }

    private static string ExtractJson(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.OrdinalIgnoreCase))
        {
            var start = trimmed.IndexOf('{');
            var end = trimmed.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return trimmed[start..(end + 1)];
            }
        }

        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            return trimmed[firstBrace..(lastBrace + 1)];
        }

        return trimmed;
    }

    private static NutritionRecord? MapJsonToRecord(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string? productName = null;
            if (root.TryGetProperty("productName", out var pn) && pn.ValueKind == JsonValueKind.String)
            {
                productName = pn.GetString();
            }

            int? energyKcal = null;
            if (root.TryGetProperty("energyKcal", out var ek) && ek.ValueKind == JsonValueKind.Number)
            {
                energyKcal = ek.GetInt32();
            }

            decimal? protein = null;
            if (root.TryGetProperty("proteinGrams", out var pr) && pr.ValueKind == JsonValueKind.Number)
            {
                protein = pr.GetDecimal();
            }

            decimal? fat = null;
            if (root.TryGetProperty("fatGrams", out var ft) && ft.ValueKind == JsonValueKind.Number)
            {
                fat = ft.GetDecimal();
            }

            decimal? carbs = null;
            if (root.TryGetProperty("carbohydratesGrams", out var cb) && cb.ValueKind == JsonValueKind.Number)
            {
                carbs = cb.GetDecimal();
            }

            decimal? salt = null;
            if (root.TryGetProperty("saltGrams", out var sg) && sg.ValueKind == JsonValueKind.Number)
            {
                salt = sg.GetDecimal();
            }

            if (energyKcal is null && protein is null && fat is null && carbs is null && salt is null)
            {
                return null;
            }

            return new NutritionRecord(
                ProductName: productName ?? "Unknown",
                EnergyKcal: energyKcal ?? 0,
                ProteinGrams: protein ?? 0m,
                FatGrams: fat ?? 0m,
                CarbohydratesGrams: carbs ?? 0m,
                SaltGrams: salt ?? 0m);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
