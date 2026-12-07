namespace ZabkaPurchaseAnalyzer.Cli;

using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Export;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using ZabkaPurchaseAnalyzer.Core.Parsing;
using ZabkaPurchaseAnalyzer.Core.Scraping;

/// <summary>
/// Aggregates the analysis library services used by the CLI application.
/// </summary>
/// <remarks>
/// Passing dependencies explicitly keeps the CLI application testable: tests can
/// supply fakes or real implementations without building the full DI container.
/// </remarks>
public sealed class CliDependencies
{
    /// <summary>Gets the SQLite connection string used by the analysis library.</summary>
    public required string ConnectionString { get; init; }

    /// <summary>Gets the database initialiser run before any command executes.</summary>
    public required IDbInitializer DbInitializer { get; init; }

    /// <summary>Gets the receipt parser.</summary>
    public required IReceiptParser Parser { get; init; }

    /// <summary>Gets the receipt archiver.</summary>
    public required IReceiptArchiver Archiver { get; init; }

    /// <summary>Gets the receipt repository.</summary>
    public required IReceiptRepository ReceiptRepository { get; init; }

    /// <summary>Gets the nutrition client.</summary>
    public required INutritionClient NutritionClient { get; init; }

    /// <summary>Gets the OCR service.</summary>
    public required IOcrService OcrService { get; init; }

    /// <summary>Gets the spend analytics service.</summary>
    public required ISpendAnalytics SpendAnalytics { get; init; }

    /// <summary>Gets the product frequency service.</summary>
    public required IProductFrequency ProductFrequency { get; init; }

    /// <summary>Gets the JSON exporter.</summary>
    public required IJsonExporter JsonExporter { get; init; }

    /// <summary>Gets the scraper.</summary>
    public required IScraper Scraper { get; init; }
}
