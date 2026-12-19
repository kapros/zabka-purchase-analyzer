namespace ZabkaPurchaseAnalyzer.Cli.Tests;

using System.Text;
using System.Text.Json;
using ZabkaPurchaseAnalyzer.Cli;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Export;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using ZabkaPurchaseAnalyzer.Core.Parsing;
using ZabkaPurchaseAnalyzer.Core.Scraping;

/// <summary>
/// Sets up an isolated CLI environment backed by a temporary SQLite database and archive folder.
/// </summary>
internal sealed class CliTestContext : IDisposable
{
    private readonly string _root;

    public CliTestContext(IOcrService? ocrService = null)
    {
        _root = Path.Combine(Directory.GetCurrentDirectory(), "zabka-cli-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        var dbPath = Path.Combine(_root, "test.db");
        ArchivePath = Path.Combine(_root, "archive");
        var connectionString = $"Data Source={dbPath}";

        var initializer = new DbInitializer();
        initializer.Initialize(connectionString);

        var receiptRepository = new ReceiptRepository(connectionString);
        var nutritionRepository = new NutritionRepository(connectionString);

        Dependencies = new CliDependencies
        {
            ConnectionString = connectionString,
            DbInitializer = initializer,
            Parser = new ReceiptParser(),
            Archiver = new ReceiptArchiver(ArchivePath),
            ReceiptRepository = receiptRepository,
            NutritionClient = new LocalNutritionClient(nutritionRepository),
            OcrService = ocrService ?? new NullOcrService(),
            SpendAnalytics = new SpendAnalytics(connectionString),
            ProductFrequency = new ProductFrequency(connectionString),
            JsonExporter = new JsonExporter(receiptRepository, nutritionRepository),
            Scraper = new NullScraper(new ScraperStateStore(connectionString)),
        };
    }

    public string ArchivePath { get; }

    public CliDependencies Dependencies { get; }

    public string WorkingDirectory => _root;

    /// <summary>
    /// Runs the CLI with the supplied arguments and captures its exit code and output.
    /// </summary>
    public async Task<CliRunResult> RunAsync(string[] args, string? input = null)
    {
        var output = new StringWriter();
        var reader = new StringReader(input ?? string.Empty);
        var application = new CliApplication(Dependencies, output, reader);

        var exitCode = await application.RunAsync(args);
        return new CliRunResult(exitCode, output.ToString());
    }

    /// <summary>
    /// Writes a valid eParagon JSON file and returns its path.
    /// </summary>
    public string CreateReceiptFile(
        long documentNumber = 1001,
        string storeId = "K1",
        string saleTimestamp = "2026-12-06T10:00:00+01:00",
        int totalGrosz = 1234,
        string productName = "Milk",
        decimal quantity = 2m,
        int unitPriceGrosz = 500,
        int grossTotalGrosz = 1000)
    {
        var payload = new
        {
            dokument = new
            {
                paragon = new
                {
                    nrDok = documentNumber,
                    nrKasy = storeId,
                    zakSprzed = saleTimestamp,
                    podsum = new { sumaBrutto = totalGrosz },
                    pozycja = new object[]
                    {
                        new
                        {
                            towar = new
                            {
                                nazwa = productName,
                                ilosc = quantity,
                                cena = unitPriceGrosz,
                                brutto = grossTotalGrosz,
                                jm = "szt",
                                idStPTU = "A",
                            },
                        },
                    },
                },
            },
        };

        var payloadJson = JsonSerializer.Serialize(payload);
        var jwt = $"{Base64Url("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{Base64Url(payloadJson)}.signature";
        var fileContent = $"{{\"data\":\"{jwt}\"}}";

        var path = Path.Combine(_root, $"receipt-{documentNumber}-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, fileContent, new UTF8Encoding(false));
        return path;
    }

    /// <summary>
    /// Builds a path inside the isolated working directory.
    /// </summary>
    public string InWorkingDirectory(string fileName) => Path.Combine(_root, fileName);

    private static string Base64Url(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // Temporary test data: ignore cleanup failures caused by lingering file handles.
        }
        catch (UnauthorizedAccessException)
        {
            // Temporary test data: ignore cleanup failures caused by lingering file handles.
        }
    }
}

/// <summary>
/// The outcome of a single CLI invocation.
/// </summary>
internal sealed record CliRunResult(int ExitCode, string Output);
