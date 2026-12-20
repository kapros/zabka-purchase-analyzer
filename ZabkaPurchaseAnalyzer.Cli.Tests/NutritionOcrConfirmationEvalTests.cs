namespace ZabkaPurchaseAnalyzer.Cli.Tests;

using ZabkaPurchaseAnalyzer.Cli;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using FluentAssertions;
using Xunit;

/// <summary>
/// Evaluation harness for the nutrition OCR confirmation and correction flow.
///
/// These evals prove that after scanning a food label:
///   1. Identified nutritional values are presented to the user for confirmation.
///   2. Declining confirmation enters a correction flow (energy, macros, salt, product name).
///   3. Corrected values are persisted when the user confirms.
///   4. Choosing "always trust" marks the record as trusted.
///   5. Already-trusted products are auto-saved without re-prompting.
///
/// Unlike the integration tests in <see cref="CliCommandTests"/>, these evals focus on
/// deterministic, isolated scenarios with explicit expected outcomes, mirroring the
/// convention established by <see cref="ZabkaPurchaseAnalyzer.Core.Tests.Database.DatabaseToolCallEvalTests"/>.
/// </summary>
public sealed class NutritionOcrConfirmationEvalTests
{
    [Fact]
    public async Task Ocr_ValidValues_PresentsTable_AndAwaitsConfirmation()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — decline confirmation without entering corrections, so no save occurs.
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, "n\n\n");

        // Assert — the identified values table must be shown before any confirmation prompt.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Identified nutritional values (per 100 g/ml):");
        result.Output.Should().Contain("Test Bread");
        result.Output.Should().Contain("265");
        result.Output.Should().Contain("Confirm? (y)es / (n)o / (a)lways trust:");
        result.Output.Should().Contain("What is wrong with the identified values?");

        // And nothing should be persisted.
        var stored = context.Dependencies.NutritionClient.Get("Test Bread");
        stored.IsOk.Should().BeFalse();
    }

    [Fact]
    public async Task Ocr_DeclineAndCorrectEnergy_ThenConfirm_SavesCorrectedEnergy()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — decline, pick energy (1), correct to 300 kcal, then confirm.
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, "n\n1\n300\ny\n");

        // Assert — corrected energy is persisted; other values remain as OCR'd.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Saved nutrition record for 'Test Bread'");

        var stored = context.Dependencies.NutritionClient.Get("Test Bread");
        stored.IsOk.Should().BeTrue();
        stored.Ok!.EnergyKcal.Should().Be(300, "the corrected energy value should be persisted");
        stored.Ok!.ProteinGrams.Should().BeApproximately(9m, 0.001m, "uncorrected macros should retain OCR values");
        stored.Ok!.IsTrusted.Should().BeFalse();
    }

    [Fact]
    public async Task Ocr_DeclineAndCorrectMacros_ThenConfirm_SavesCorrectedMacros()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — decline, pick protein (2), correct to 12 g, then confirm.
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, "n\n2\n12\ny\n");

        // Assert — corrected protein is persisted; energy and other macros unchanged.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Saved nutrition record for 'Test Bread'");

        var stored = context.Dependencies.NutritionClient.Get("Test Bread");
        stored.IsOk.Should().BeTrue();
        stored.Ok!.ProteinGrams.Should().BeApproximately(12m, 0.001m, "the corrected protein value should be persisted");
        stored.Ok!.EnergyKcal.Should().Be(265, "uncorrected energy should retain OCR value");
        stored.Ok!.FatGrams.Should().BeApproximately(3.2m, 0.001m);
        stored.Ok!.CarbohydratesGrams.Should().BeApproximately(49m, 0.001m);
        stored.Ok!.SaltGrams.Should().BeApproximately(1.5m, 0.001m);
    }

    [Fact]
    public async Task Ocr_DeclineAndCorrectProductName_ThenConfirm_SavesWithNewName()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — decline, pick product name (6), correct to "Rye Bread", then confirm.
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, "n\n6\nRye Bread\ny\n");

        // Assert — record is stored under the corrected product name.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Saved nutrition record for 'Rye Bread'");

        var stored = context.Dependencies.NutritionClient.Get("Rye Bread");
        stored.IsOk.Should().BeTrue();
        stored.Ok!.ProductName.Should().Be("Rye Bread");
        stored.Ok!.EnergyKcal.Should().Be(265);
        stored.Ok!.ProteinGrams.Should().BeApproximately(9m, 0.001m);
    }

    [Fact]
    public async Task Ocr_DeclineAndCorrectAllValues_ThenConfirm_SavesAllCorrected()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — decline, pick all values (7), correct every field, then confirm.
        var result = await context.RunAsync(
            new[] { "nutrition", "ocr" },
            "n\n7\n500\n15\n8\n60\n2.0\nWhole Grain Loaf\ny\n");

        // Assert — all corrected values are persisted.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Saved nutrition record for 'Whole Grain Loaf'");

        var stored = context.Dependencies.NutritionClient.Get("Whole Grain Loaf");
        stored.IsOk.Should().BeTrue();
        stored.Ok!.EnergyKcal.Should().Be(500, "corrected energy");
        stored.Ok!.ProteinGrams.Should().BeApproximately(15m, 0.001m, "corrected protein");
        stored.Ok!.FatGrams.Should().BeApproximately(8m, 0.001m, "corrected fat");
        stored.Ok!.CarbohydratesGrams.Should().BeApproximately(60m, 0.001m, "corrected carbohydrates");
        stored.Ok!.SaltGrams.Should().BeApproximately(2m, 0.001m, "corrected salt");
        stored.Ok!.ProductName.Should().Be("Whole Grain Loaf", "corrected product name");
    }

    [Fact]
    public async Task Ocr_AlwaysTrust_MarksRecordAsTrusted()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — choose "always trust" (a) on first scan.
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, "a\n");

        // Assert — record is saved with IsTrusted = true.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Saved and trusted nutrition record for 'Test Bread'");
        result.Output.Should().Contain("Future scans will be auto-accepted");

        var stored = context.Dependencies.NutritionClient.Get("Test Bread");
        stored.IsOk.Should().BeTrue();
        stored.Ok!.IsTrusted.Should().BeTrue();
    }

    [Fact]
    public async Task Ocr_AlreadyTrustedProduct_AutoSavesWithoutConfirmation()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Pre-save a trusted record for "Test Bread".
        var trusted = new NutritionRecord(
            ProductName: "Test Bread",
            EnergyKcal: 265,
            ProteinGrams: 9m,
            FatGrams: 3.2m,
            CarbohydratesGrams: 49m,
            SaltGrams: 1.5m,
            IsTrusted: true);
        context.Dependencies.NutritionClient.Upsert(trusted);

        // Act — scan again; no confirmation input should be needed.
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, string.Empty);

        // Assert — record is auto-saved without showing the confirmation prompt.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("Auto-saved trusted nutrition record for 'Test Bread'");
        result.Output.Should().NotContain("Confirm?");
        result.Output.Should().NotContain("What is wrong with the identified values?");
    }

    [Fact]
    public async Task Ocr_DeclineWithoutCorrection_DoesNotPersist()
    {
        // Arrange
        using var context = new CliTestContext(new FakeOcrService());

        // Act — decline and provide no correction input (empty correction menu answer).
        var result = await context.RunAsync(new[] { "nutrition", "ocr" }, "n\n\n");

        // Assert — nothing is saved.
        result.ExitCode.Should().Be(0);
        result.Output.Should().Contain("What is wrong with the identified values?");

        var stored = context.Dependencies.NutritionClient.Get("Test Bread");
        stored.IsOk.Should().BeFalse();
    }

    private sealed class FakeOcrService : IOcrService
    {
        public Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream)
            => Task.FromResult(Result<NutritionRecord, OcrError>.Success(
                new NutritionRecord(
                    ProductName: "Test Bread",
                    EnergyKcal: 265,
                    ProteinGrams: 9m,
                    FatGrams: 3.2m,
                    CarbohydratesGrams: 49m,
                    SaltGrams: 1.5m)));
    }
}