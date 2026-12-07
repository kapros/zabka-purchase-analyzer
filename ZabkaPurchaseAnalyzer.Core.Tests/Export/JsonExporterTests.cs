namespace ZabkaPurchaseAnalyzer.Core.Tests.Export;

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading;
using FsCheck;
using FsCheck.Fluent;
using FluentAssertions;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Export;

/// <summary>
/// Unit and property tests for <see cref="JsonExporter"/> covering Requirements 8.1 - 8.5.
/// </summary>
public class JsonExporterTests : IDisposable
{
    private static readonly JsonSerializerOptions DeserializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly string[] SampleProductNames =
    {
        "Żabka Chleb",
        "Mleko 2%",
        "Kawa Ziarnista",
        "Batonik Mleczny",
        "Woda Mineralna",
        "Ser Żółty",
        "Jogurt Naturalny",
        "Bułka Kajzerka",
        "Sok Pomarańczowy",
        "Masło Extra",
    };

    private readonly List<string> _tempDirectories = new();

    public void Dispose()
    {
        foreach (var directory in _tempDirectories)
        {
            DeleteDirectory(directory);
        }

        _tempDirectories.Clear();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ExportReceipts_WithStoredReceipts_ShouldSerialiseAllDataWithCamelCaseAndUtf8()
    {
        // Arrange
        var root = CreateTempDirectory();
        var connectionString = CreateInitializedDatabase(root);
        var receipts = new ReceiptRepository(connectionString);

        var receipt = new Receipt(
            DocumentNumber: 987654321,
            StoreId: "STORE-1234",
            SaleTimestamp: new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero),
            TotalGrosz: 8500,
            LineItems: new List<LineItem>
            {
                new("Żabka Chleb", 2m, 1500, 3000, "szt", "B"),
                new("Mleko 2%", 1m, 2500, 2500, "l", "B"),
            },
            Discounts: new List<Discount> { new("Żabka Chleb", 500) });

        receipts.Insert(receipt).IsOk.Should().BeTrue();
        var stored = receipts.GetAll();
        stored.IsOk.Should().BeTrue();

        var outputPath = Path.Combine(root, "receipts.json");
        var exporter = new JsonExporter(receipts, new NutritionRepository(connectionString));

        // Act
        var result = exporter.ExportReceipts(outputPath);

        // Assert
        result.IsOk.Should().BeTrue($"export should succeed, but got: {result.Error?.Description}");
        result.Ok.Should().Be(outputPath);
        File.Exists(outputPath).Should().BeTrue();

        var bytes = File.ReadAllBytes(outputPath);
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        hasBom.Should().BeFalse("the export should be written as UTF-8 without a byte order mark");

        var json = Encoding.UTF8.GetString(bytes);
        json.Should().Contain("\"documentNumber\"");
        json.Should().Contain("\"storeId\"");
        json.Should().Contain("\"saleTimestamp\"");
        json.Should().Contain("\"totalGrosz\"");
        json.Should().Contain("\"lineItems\"");
        json.Should().Contain("\"discounts\"");
        json.Should().NotContain("\"DocumentNumber\"");
        json.Should().Contain("Żabka Chleb", "non-ASCII characters should remain readable UTF-8");
        json.Should().NotContain("\\u017B");

        var reimported = JsonSerializer.Deserialize<List<Receipt>>(json, DeserializerOptions);
        reimported.Should().NotBeNull();
        reimported!.Should().BeEquivalentTo(stored.Ok);
    }

    [Fact]
    public void ExportReceipts_WithoutOutputPath_ShouldUseDatedDefaultFileNameInCurrentDirectory()
    {
        // Arrange
        var root = CreateTempDirectory();
        var connectionString = CreateInitializedDatabase(root);
        var receipts = new ReceiptRepository(connectionString);
        var exporter = new JsonExporter(receipts, new NutritionRepository(connectionString));

        // Act
        var result = exporter.ExportReceipts();

        // Assert
        result.IsOk.Should().BeTrue($"export should succeed, but got: {result.Error?.Description}");

        var path = result.Ok!;
        try
        {
            Path.GetDirectoryName(path).Should().Be(Directory.GetCurrentDirectory());
            var expectedFileName = $"receipts-{DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json";
            Path.GetFileName(path).Should().Be(expectedFileName);
            File.Exists(path).Should().BeTrue();
        }
        finally
        {
            DeleteFile(path);
        }
    }

    [Fact]
    public void ExportReceipts_WhenNoReceiptsStored_ShouldWriteEmptyJsonArray()
    {
        // Arrange
        var root = CreateTempDirectory();
        var connectionString = CreateInitializedDatabase(root);
        var receipts = new ReceiptRepository(connectionString);
        var exporter = new JsonExporter(receipts, new NutritionRepository(connectionString));
        var outputPath = Path.Combine(root, "receipts.json");

        // Act
        var result = exporter.ExportReceipts(outputPath);

        // Assert
        result.IsOk.Should().BeTrue();
        File.ReadAllText(outputPath).Trim().Should().Be("[]");
    }

    [Fact]
    public void ExportNutrition_WithStoredRecords_ShouldSerialiseAllRecords()
    {
        // Arrange
        var root = CreateTempDirectory();
        var connectionString = CreateInitializedDatabase(root);
        var nutrition = new NutritionRepository(connectionString);

        nutrition.Upsert(new NutritionRecord("Chleb", 265, 9m, 3.2m, 49m, 1.5m)).IsOk.Should().BeTrue();
        nutrition.Upsert(new NutritionRecord("Mleko", 64, 3.4m, 3.6m, 4.7m, 0.1m)).IsOk.Should().BeTrue();

        var stored = nutrition.GetAll();
        stored.IsOk.Should().BeTrue();
        stored.Ok!.Count.Should().Be(2);

        var outputPath = Path.Combine(root, "nutrition.json");
        var exporter = new JsonExporter(new ReceiptRepository(connectionString), nutrition);

        // Act
        var result = exporter.ExportNutrition(outputPath);

        // Assert
        result.IsOk.Should().BeTrue($"export should succeed, but got: {result.Error?.Description}");
        result.Ok.Should().Be(outputPath);

        var json = File.ReadAllText(outputPath);
        json.Should().Contain("\"productName\"");
        json.Should().Contain("\"energyKcal\"");
        json.Should().Contain("\"proteinGrams\"");
        json.Should().NotContain("\"ProductName\"");

        var reimported = JsonSerializer.Deserialize<List<NutritionRecord>>(json, DeserializerOptions);
        reimported.Should().NotBeNull();
        reimported!.Should().BeEquivalentTo(stored.Ok);
    }

    [Fact]
    public void ExportNutrition_WithoutOutputPath_ShouldUseDatedDefaultFileNameInCurrentDirectory()
    {
        // Arrange
        var root = CreateTempDirectory();
        var connectionString = CreateInitializedDatabase(root);
        var nutrition = new NutritionRepository(connectionString);
        var exporter = new JsonExporter(new ReceiptRepository(connectionString), nutrition);

        // Act
        var result = exporter.ExportNutrition();

        // Assert
        result.IsOk.Should().BeTrue($"export should succeed, but got: {result.Error?.Description}");

        var path = result.Ok!;
        try
        {
            Path.GetDirectoryName(path).Should().Be(Directory.GetCurrentDirectory());
            var expectedFileName = $"nutrition-{DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json";
            Path.GetFileName(path).Should().Be(expectedFileName);
            File.Exists(path).Should().BeTrue();
        }
        finally
        {
            DeleteFile(path);
        }
    }

    [Fact]
    public void Export_WhenOutputPathIsUnwritable_ShouldReturnExportError()
    {
        // Arrange
        var root = CreateTempDirectory();
        var connectionString = CreateInitializedDatabase(root);
        var exporter = new JsonExporter(new ReceiptRepository(connectionString), new NutritionRepository(connectionString));

        // Act - the root folder itself is a directory, so it cannot be written as a file.
        var result = exporter.ExportReceipts(root);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ExportError>();
    }

    [Fact]
    public void ExportReceipts_WhenRepositoryFails_ShouldReturnExportError()
    {
        // Arrange
        const string invalidConnectionString = "Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db";
        var exporter = new JsonExporter(
            new ReceiptRepository(invalidConnectionString),
            new NutritionRepository(invalidConnectionString));

        // Act
        var result = exporter.ExportReceipts();

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ExportError>();
        result.Error!.Description.Should().Contain("receipts");
    }

    [Fact]
    public void ExportNutrition_WhenRepositoryFails_ShouldReturnExportError()
    {
        // Arrange
        const string invalidConnectionString = "Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db";
        var exporter = new JsonExporter(
            new ReceiptRepository(invalidConnectionString),
            new NutritionRepository(invalidConnectionString));

        // Act
        var result = exporter.ExportNutrition();

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ExportError>();
        result.Error!.Description.Should().Contain("nutrition");
    }

    [Fact]
    public void Property6_JsonExportReceipts_ShouldRoundTripForArbitraryData()
    {
        var property = Prop.ForAll<int, int>((seed, _) =>
        {
            var root = CreateTempDirectory();
            try
            {
                var connectionString = CreateInitializedDatabase(root);
                var receipts = new ReceiptRepository(connectionString);

                foreach (var receipt in GenerateReceipts(seed))
                {
                    receipts.Insert(receipt);
                }

                var stored = receipts.GetAll();
                if (!stored.IsOk)
                {
                    return false;
                }

                var outputPath = Path.Combine(root, "export.json");
                var exporter = new JsonExporter(receipts, new NutritionRepository(connectionString));
                var export = exporter.ExportReceipts(outputPath);
                if (!export.IsOk)
                {
                    return false;
                }

                var json = File.ReadAllText(outputPath);
                var reimported = JsonSerializer.Deserialize<List<Receipt>>(json, DeserializerOptions);

                return reimported is not null && ReceiptsEquivalent(stored.Ok!, reimported);
            }
            finally
            {
                DeleteDirectory(root);
            }
        });

        property.QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Property6_JsonExportNutrition_ShouldRoundTripForArbitraryData()
    {
        var property = Prop.ForAll<int, int>((seed, _) =>
        {
            var root = CreateTempDirectory();
            try
            {
                var connectionString = CreateInitializedDatabase(root);
                var nutrition = new NutritionRepository(connectionString);

                foreach (var record in GenerateNutrition(seed))
                {
                    nutrition.Upsert(record);
                }

                var stored = nutrition.GetAll();
                if (!stored.IsOk)
                {
                    return false;
                }

                var outputPath = Path.Combine(root, "nutrition.json");
                var exporter = new JsonExporter(new ReceiptRepository(connectionString), nutrition);
                var export = exporter.ExportNutrition(outputPath);
                if (!export.IsOk)
                {
                    return false;
                }

                var json = File.ReadAllText(outputPath);
                var reimported = JsonSerializer.Deserialize<List<NutritionRecord>>(json, DeserializerOptions);

                return reimported is not null && stored.Ok!.SequenceEqual(reimported);
            }
            finally
            {
                DeleteDirectory(root);
            }
        });

        property.QuickCheckThrowOnFailure();
    }

    private static bool ReceiptsEquivalent(IReadOnlyList<Receipt> left, IReadOnlyList<Receipt> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            var a = left[i];
            var b = right[i];

            if (a.DocumentNumber != b.DocumentNumber ||
                a.StoreId != b.StoreId ||
                a.SaleTimestamp != b.SaleTimestamp ||
                a.TotalGrosz != b.TotalGrosz ||
                !a.LineItems.SequenceEqual(b.LineItems) ||
                !a.Discounts.SequenceEqual(b.Discounts))
            {
                return false;
            }
        }

        return true;
    }

    private static IReadOnlyList<Receipt> GenerateReceipts(int seed)
    {
        var random = new Random(seed);
        var receipts = new List<Receipt>();
        var receiptCount = random.Next(0, 4);

        for (var i = 0; i < receiptCount; i++)
        {
            var saleTimestamp = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero)
                .ToOffset(TimeSpan.FromHours(random.Next(-12, 15)))
                .AddMinutes(random.Next(0, 60 * 24 * 3650))
                .AddSeconds(random.Next(0, 86400))
                .AddTicks(random.Next(0, (int)TimeSpan.TicksPerSecond));

            var lineItems = new List<LineItem>();
            var lineItemCount = random.Next(0, 4);
            for (var j = 0; j < lineItemCount; j++)
            {
                lineItems.Add(new LineItem(
                    Name: RandomProductName(random),
                    Quantity: Math.Round((decimal)random.NextDouble() * 10, 2),
                    UnitPriceGrosz: random.Next(0, 100_000),
                    GrossTotalGrosz: random.Next(0, 100_000),
                    UnitOfMeasure: random.Next(2) == 0 ? "szt" : "kg",
                    VatRateId: "ABCDE"[random.Next(5)].ToString()));
            }

            var discounts = new List<Discount>();
            var discountCount = random.Next(0, 3);
            for (var j = 0; j < discountCount; j++)
            {
                discounts.Add(new Discount(
                    ProductName: RandomProductName(random),
                    AmountGrosz: random.Next(0, 10_000)));
            }

            receipts.Add(new Receipt(
                DocumentNumber: random.NextInt64(1, 1_000_000_000),
                StoreId: $"STORE-{random.Next(1, 9999):D4}",
                SaleTimestamp: saleTimestamp,
                TotalGrosz: random.Next(0, 1_000_000),
                LineItems: lineItems,
                Discounts: discounts));
        }

        return receipts;
    }

    private static IReadOnlyList<NutritionRecord> GenerateNutrition(int seed)
    {
        var random = new Random(seed ^ 0x5F3759DF);
        var records = new List<NutritionRecord>();
        var count = random.Next(0, 4);

        for (var i = 0; i < count; i++)
        {
            records.Add(new NutritionRecord(
                ProductName: $"Product-{i}-{random.Next(1, 100000)}",
                EnergyKcal: random.Next(0, 1000),
                ProteinGrams: Math.Round((decimal)random.NextDouble() * 50, 2),
                FatGrams: Math.Round((decimal)random.NextDouble() * 50, 2),
                CarbohydratesGrams: Math.Round((decimal)random.NextDouble() * 100, 2),
                SaltGrams: Math.Round((decimal)random.NextDouble() * 10, 2)));
        }

        return records;
    }

    private static string RandomProductName(Random random) =>
        SampleProductNames[random.Next(SampleProductNames.Length)];

    private string CreateInitializedDatabase(string directory)
    {
        var dbPath = Path.Combine(directory, $"{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        new DbInitializer().Initialize(connectionString).IsOk.Should().BeTrue();
        return connectionString;
    }

    private string CreateTempDirectory()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"zabka-export-{Guid.NewGuid()}");
        Directory.CreateDirectory(directory);
        _tempDirectories.Add(directory);
        return directory;
    }

    private static void DeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup; the OS will reclaim leftover temp files.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup; the OS will reclaim leftover temp files.
        }
    }

    private static void DeleteDirectory(string directory)
    {
        // Give SQLite a moment to release its file locks before deleting.
        Thread.Sleep(50);
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup; the OS will reclaim leftover temp files.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup; the OS will reclaim leftover temp files.
        }
    }
}
