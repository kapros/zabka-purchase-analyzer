namespace ZabkaPurchaseAnalyzer.Core.Export;

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Exports receipts and nutrition records from the repository layer to camelCase, UTF-8 JSON files.
/// </summary>
public sealed class JsonExporter : IJsonExporter
{
    internal const string ReceiptsExportType = "receipts";
    internal const string NutritionExportType = "nutrition";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // UTF-8 without a byte order mark, so the output is valid UTF-8 for other tools.
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IReceiptRepository _receiptRepository;
    private readonly INutritionRepository _nutritionRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonExporter"/> class.
    /// </summary>
    /// <param name="receiptRepository">The repository providing the receipts to export.</param>
    /// <param name="nutritionRepository">The repository providing the nutrition records to export.</param>
    public JsonExporter(IReceiptRepository receiptRepository, INutritionRepository nutritionRepository)
    {
        ArgumentNullException.ThrowIfNull(receiptRepository);
        ArgumentNullException.ThrowIfNull(nutritionRepository);

        _receiptRepository = receiptRepository;
        _nutritionRepository = nutritionRepository;
    }

    /// <inheritdoc/>
    public Result<string, ExportError> ExportReceipts(string? outputPath = null)
    {
        var receipts = _receiptRepository.GetAll();
        if (!receipts.IsOk)
        {
            return Result<string, ExportError>.Fail(new ExportError(
                Description: $"Failed to retrieve receipts for export: {receipts.Error!.Message}"));
        }

        return WriteJson(receipts.Ok!, ReceiptsExportType, outputPath);
    }

    /// <inheritdoc/>
    public Result<string, ExportError> ExportNutrition(string? outputPath = null)
    {
        var nutrition = _nutritionRepository.GetAll();
        if (!nutrition.IsOk)
        {
            return Result<string, ExportError>.Fail(new ExportError(
                Description: $"Failed to retrieve nutrition records for export: {nutrition.Error!.Message}"));
        }

        return WriteJson(nutrition.Ok!, NutritionExportType, outputPath);
    }

    private static Result<string, ExportError> WriteJson<TPayload>(TPayload payload, string exportType, string? outputPath)
    {
        try
        {
            var path = ResolveOutputPath(outputPath, exportType);
            var json = JsonSerializer.Serialize(payload, SerializerOptions);
            File.WriteAllText(path, json, Utf8WithoutBom);

            return Result<string, ExportError>.Success(path);
        }
        catch (Exception ex)
        {
            return Result<string, ExportError>.Fail(new ExportError(
                Description: $"Failed to export {exportType} to JSON: {ex.Message}"));
        }
    }

    private static string ResolveOutputPath(string? outputPath, string exportType)
    {
        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            return outputPath;
        }

        var dateStamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var fileName = $"{exportType}-{dateStamp}.json";

        return Path.Combine(Directory.GetCurrentDirectory(), fileName);
    }
}
