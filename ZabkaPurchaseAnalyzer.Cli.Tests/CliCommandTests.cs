namespace ZabkaPurchaseAnalyzer.Cli.Tests;

using FluentAssertions;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Nutrition;

/// <summary>
/// Integration tests exercising the CLI command surface end to end.
/// </summary>
public sealed class CliCommandTests
{
    [Fact]
    public async Task Help_PrintsCommands_AndReturnsZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "--help" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Usage: zabka-analyzer");
        result.Output.Should().Contain("sync");
        result.Output.Should().Contain("import <file>");
        result.Output.Should().Contain("top-products");
        result.Output.Should().Contain("export");
    }

    [Fact]
    public async Task UnknownCommand_ReturnsNonZero_AndReportsError()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "frobnicate" });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Unrecognised command 'frobnicate'");
    }

    [Fact]
    public async Task Import_ValidReceipt_ArchivesAndPersists()
    {
        using var context = new CliTestContext();
        var file = context.CreateReceiptFile();

        var result = await context.RunAsync(new[] { "import", file });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Imported receipt 1001");
        Directory.EnumerateFiles(context.ArchivePath).Should().ContainSingle();
    }

    [Fact]
    public async Task Import_DuplicateReceipt_ReturnsNonZero()
    {
        using var context = new CliTestContext();
        var first = context.CreateReceiptFile(documentNumber: 2001);
        var second = context.CreateReceiptFile(documentNumber: 2001);

        (await context.RunAsync(new[] { "import", first })).ExitCode.Should().Be(0);
        var result = await context.RunAsync(new[] { "import", second });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Duplicate receipt");
    }

    [Fact]
    public async Task Import_MissingFile_ReturnsNonZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "import", context.InWorkingDirectory("missing.json") });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Parse error");
    }

    [Fact]
    public async Task Analytics_AfterImport_ReportsSpend()
    {
        using var context = new CliTestContext();
        var file = context.CreateReceiptFile(totalGrosz: 1234);
        await context.RunAsync(new[] { "import", file });

        var result = await context.RunAsync(new[] { "analytics", "--period", "month" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("2026-12");
        result.Output.Should().Contain("12.34");
    }

    [Fact]
    public async Task Analytics_EmptyDatabase_ReturnsZeroWithMessage()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "analytics" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("No receipts found");
    }

    [Fact]
    public async Task Analytics_InvalidPeriod_ReturnsNonZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "analytics", "--period", "quarter" });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Invalid --period");
    }

    [Fact]
    public async Task TopProducts_AfterImport_ListsProduct()
    {
        using var context = new CliTestContext();
        var file = context.CreateReceiptFile(productName: "Butter", quantity: 3m);
        await context.RunAsync(new[] { "import", file });

        var result = await context.RunAsync(new[] { "top-products", "--limit", "5" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Butter");
    }

    [Fact]
    public async Task TopProducts_InvalidLimit_ReturnsNonZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "top-products", "--limit", "0" });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Invalid --limit");
    }

    [Fact]
    public async Task LeastProducts_EmptyDatabase_ReturnsZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "least-products" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("No products found");
    }

    [Fact]
    public async Task ExportReceipts_WritesJsonFile()
    {
        using var context = new CliTestContext();
        var file = context.CreateReceiptFile(productName: "Yogurt");
        await context.RunAsync(new[] { "import", file });
        var outputPath = context.InWorkingDirectory("receipts.json");

        var result = await context.RunAsync(new[] { "export", "receipts", "--output", outputPath });

        result.ExitCode.Should().Be(0);
        File.Exists(outputPath).Should().BeTrue();
        File.ReadAllText(outputPath).Should().Contain("Yogurt");
    }

    [Fact]
    public async Task ExportNutrition_WritesJsonFile()
    {
        using var context = new CliTestContext();
        var outputPath = context.InWorkingDirectory("nutrition.json");

        var result = await context.RunAsync(new[] { "export", "nutrition", "--output", outputPath });

        result.ExitCode.Should().Be(0);
        File.Exists(outputPath).Should().BeTrue();
    }

    [Fact]
    public async Task Export_UnknownSubcommand_ReturnsNonZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "export", "everything" });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Unrecognised export subcommand");
    }

    [Fact]
    public async Task NutritionAdd_ValidInput_SavesRecord()
    {
        using var context = new CliTestContext();
        var input = string.Join('\n', "Banana", "89", "1.1", "0.3", "23", "0");

        var result = await context.RunAsync(new[] { "nutrition", "add" }, input);

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Saved nutrition record for 'Banana'");
    }

    [Fact]
    public async Task NutritionAdd_InvalidEnergy_ReturnsNonZero()
    {
        using var context = new CliTestContext();
        var input = string.Join('\n', "Banana", "not-a-number", "1.1", "0.3", "23", "0");

        var result = await context.RunAsync(new[] { "nutrition", "add" }, input);

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("Validation error");
    }

    [Fact]
    public async Task NutritionAdd_MissingProductName_ReturnsNonZero()
    {
        using var context = new CliTestContext();
        var input = string.Join('\n', "", "89", "1.1", "0.3", "23", "0");

        var result = await context.RunAsync(new[] { "nutrition", "add" }, input);

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("product name is required");
    }

    private sealed class FakeOcrService : IOcrService
    {
        public Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream)
            => Task.FromResult(Result<NutritionRecord, OcrError>.Success(new NutritionRecord(
                ProductName: "Test Bread",
                EnergyKcal: 265,
                ProteinGrams: 9m,
                FatGrams: 3.2m,
                CarbohydratesGrams: 49m,
                SaltGrams: 1.5m)));
    }

    [Fact]
    public async Task NutritionOcr_ValidImage_SavesRecordToDatabase()
    {
        using var context = new CliTestContext(new FakeOcrService());

        var result = await context.RunAsync(new[] { "nutrition", "ocr" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("OCR extracted and saved nutrition record for 'Test Bread'");

        var getResult = context.Dependencies.NutritionClient.Get("Test Bread");
        getResult.IsOk.Should().BeTrue();
        getResult.Ok!.EnergyKcal.Should().Be(265);
        getResult.Ok!.ProteinGrams.Should().BeApproximately(9m, 0.001m);
    }

    [Fact]
    public async Task NutritionOcr_OcrFailure_ReturnsNonZero()
    {
        using var context = new CliTestContext(new FailingOcrService());

        var result = await context.RunAsync(new[] { "nutrition", "ocr" });

        result.ExitCode.Should().NotBe(0);
        result.Output.Should().Contain("OCR error");
    }

    private sealed class FailingOcrService : IOcrService
    {
        public Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream)
            => Task.FromResult(Result<NutritionRecord, OcrError>.Fail(
                new OcrError("image unreadable")));
    }

    [Fact]
    public async Task Sync_ReturnsZero()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(new[] { "sync" });

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Sync complete");
    }

    [Fact]
    public async Task NoArguments_ShowsInteractiveMenu_AndExitsOnChoice()
    {
        using var context = new CliTestContext();

        var result = await context.RunAsync(Array.Empty<string>(), "8\n");

        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("What would you like to do?");
        result.Output.Should().Contain("Exit");
    }
}
