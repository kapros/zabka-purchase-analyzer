using FluentAssertions;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Nutrition;

public class NutritionRecordParserTests
{
    [Fact]
    public void TryParse_CompleteTable_ReturnsAllValues()
    {
        var text = """
            Product: Whole grain bread
            Energy: 265 kcal
            Protein: 9.0 g
            Fat: 3.2 g
            Carbohydrates: 49.0 g
            Salt: 1.5 g
            """;

        var ok = NutritionRecordParser.TryParse(text, out var record);

        ok.Should().BeTrue();
        record.ProductName.Should().Be("Whole grain bread");
        record.EnergyKcal.Should().Be(265);
        record.ProteinGrams.Should().BeApproximately(9.0m, 0.001m);
        record.FatGrams.Should().BeApproximately(3.2m, 0.001m);
        record.CarbohydratesGrams.Should().BeApproximately(49.0m, 0.001m);
        record.SaltGrams.Should().BeApproximately(1.5m, 0.001m);
    }

    [Fact]
    public void TryParse_EnergyGivenInKilojoules_ConvertsToKcal()
    {
        var text = """
            Energy: 1108 kJ
            Protein: 5 g
            Fat: 1 g
            Carbohydrates: 20 g
            Salt: 0.5 g
            """;

        var ok = NutritionRecordParser.TryParse(text, out var record);

        ok.Should().BeTrue();
        record.EnergyKcal.Should().Be(265); // 1108 / 4.184 = 264.8 -> 265
    }

    [Fact]
    public void TryParse_DecimalCommaSeparator_IsParsed()
    {
        var text = """
            Energy: 265,5 kcal
            Protein: 9,0 g
            Fat: 3,2 g
            Carbohydrates: 49,0 g
            Salt: 1,5 g
            """;

        var ok = NutritionRecordParser.TryParse(text, out var record);

        ok.Should().BeTrue();
        record.EnergyKcal.Should().Be(266); // 265.5 -> rounded
        record.ProteinGrams.Should().BeApproximately(9.0m, 0.001m);
        record.FatGrams.Should().BeApproximately(3.2m, 0.001m);
    }

    [Fact]
    public void TryParse_PartialTable_ReturnsTrueWithDefaultsForMissing()
    {
        var text = """
            Energy: 200 kcal
            Protein: 10 g
            """;

        var ok = NutritionRecordParser.TryParse(text, out var record);

        ok.Should().BeTrue();
        record.EnergyKcal.Should().Be(200);
        record.ProteinGrams.Should().BeApproximately(10m, 0.001m);
        record.FatGrams.Should().Be(0m);
        record.SaltGrams.Should().Be(0m);
    }

    [Fact]
    public void TryParse_EmptyText_ReturnsFalse()
    {
        var ok = NutritionRecordParser.TryParse(null, out _);
        ok.Should().BeFalse();

        ok = NutritionRecordParser.TryParse(string.Empty, out _);
        ok.Should().BeFalse();

        ok = NutritionRecordParser.TryParse("   ", out _);
        ok.Should().BeFalse();
    }

    [Fact]
    public void TryParse_UnrelatedText_ReturnsFalse()
    {
        var ok = NutritionRecordParser.TryParse("This is just a receipt with no nutrition table.", out var record);
        ok.Should().BeFalse();
    }

    [Fact]
    public void TryParse_PolishLabels_AreRecognized()
    {
        var text = """
            Chleb razowy
            Wartość energetyczna: 247 kcal
            Białko: 8.5 g
            Tłuszcz: 2.1 g
            Węglowodany: 44.0 g
            Sól: 1.2 g
            """;

        var ok = NutritionRecordParser.TryParse(text, out var record);

        ok.Should().BeTrue();
        record.ProductName.Should().Be("Chleb razowy");
        record.EnergyKcal.Should().Be(247);
        record.ProteinGrams.Should().BeApproximately(8.5m, 0.001m);
        record.FatGrams.Should().BeApproximately(2.1m, 0.001m);
        record.CarbohydratesGrams.Should().BeApproximately(44.0m, 0.001m);
        record.SaltGrams.Should().BeApproximately(1.2m, 0.001m);
    }

    [Fact]
    public void TryParse_DoesNotMatchSaturatedFatAsTotalFat()
    {
        var text = """
            Energy: 200 kcal
            Protein: 5 g
            Fat of which saturates: 1.0 g
            Carbohydrates: 30 g
            Salt: 0.5 g
            """;

        var ok = NutritionRecordParser.TryParse(text, out var record);

        ok.Should().BeTrue();
        // "Fat of which saturates" contains "saturated" prefix via lookbehind, so total fat should not match "1.0"
        record.FatGrams.Should().Be(0m);
    }
}
