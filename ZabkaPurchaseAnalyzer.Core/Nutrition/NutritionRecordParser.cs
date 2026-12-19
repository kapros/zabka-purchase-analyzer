using System.Globalization;
using System.Text.RegularExpressions;
using ZabkaPurchaseAnalyzer.Core.Domain;

namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

/// <summary>
/// Parses nutritional information from free-form text (e.g. OCR output of a nutrition table)
/// into a <see cref="NutritionRecord"/>.
/// </summary>
public static class NutritionRecordParser
{
    private static readonly Regex EnergyKcalRegex = new(
        @"(?<![\d.,])(?:energy|energetic value|kcal|kilocalories)[^\d.,]{0,40}?(\d+(?:[.,]\d+)?)\s*(?:kcal|kilo?calories)?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex EnergyKjRegex = new(
        @"(?<![\d.,])(?:energy|energetic value|kilojoules|kJ)[^\d.,]{0,40}?(\d+(?:[.,]\d+)?)\s*kJ\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ProteinRegex = new(
        @"(?:protein|białko)[^\d.,]{0,40}?(\d+(?:[.,]\d+)?)\s*g\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FatRegex = new(
        @"(?<!saturated\s)(?:fat|tłuszcz)[^\d.,]{0,40}?(\d+(?:[.,]\d+)?)\s*g\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CarbohydratesRegex = new(
        @"(?:carbohydrate|carbs|węglowodany)[^\d.,]{0,40}?(\d+(?:[.,]\d+)?)\s*g\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SaltRegex = new(
        @"(?:salt|sól)[^\d.,]{0,40}?(\d+(?:[.,]\d+)?)\s*g\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ProductNameRegex = new(
        @"(?:product|produkt|nazwa|name)\s*[:=]\s*([^\n\r]{3,80})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Attempts to parse a <see cref="NutritionRecord"/> from OCR-extracted text.
    /// </summary>
    /// <param name="text">The raw OCR text from a nutrition table image.</param>
    /// <param name="record">The parsed record when successful.</param>
    /// <returns><c>true</c> if at least one nutritional value was found; otherwise <c>false</c>.</returns>
    public static bool TryParse(string? text, out NutritionRecord record)
    {
        record = new NutritionRecord(
            ProductName: "Unknown",
            EnergyKcal: 0,
            ProteinGrams: 0m,
            FatGrams: 0m,
            CarbohydratesGrams: 0m,
            SaltGrams: 0m);

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = NormalizeText(text);

        var productName = ExtractProductName(normalized);
        if (!string.IsNullOrWhiteSpace(productName))
        {
            record = record with { ProductName = productName };
        }

        var energyKcal = ExtractEnergyKcal(normalized);
        var protein = ExtractDecimal(ProteinRegex, normalized);
        var fat = ExtractDecimal(FatRegex, normalized);
        var carbohydrates = ExtractDecimal(CarbohydratesRegex, normalized);
        var salt = ExtractDecimal(SaltRegex, normalized);

        if (energyKcal is { } ek)
        {
            record = record with { EnergyKcal = ek };
        }

        record = record with
        {
            ProteinGrams = protein ?? 0m,
            FatGrams = fat ?? 0m,
            CarbohydratesGrams = carbohydrates ?? 0m,
            SaltGrams = salt ?? 0m
        };

        return energyKcal.HasValue || protein.HasValue || fat.HasValue ||
               carbohydrates.HasValue || salt.HasValue;
    }

    private static string NormalizeText(string text)
    {
        return text.Replace('\r', ' ').Replace('\t', ' ');
    }

    private static string? ExtractProductName(string text)
    {
        var match = ProductNameRegex.Match(text);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    private static int? ExtractEnergyKcal(string text)
    {
        var kcalMatch = EnergyKcalRegex.Match(text);
        if (kcalMatch.Success && decimal.TryParse(kcalMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var kcal))
        {
            return (int)Math.Round(kcal);
        }

        var kjMatch = EnergyKjRegex.Match(text);
        if (kjMatch.Success && decimal.TryParse(kjMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var kj))
        {
            return (int)Math.Round(kj / 4.184m);
        }

        return null;
    }

    private static decimal? ExtractDecimal(Regex regex, string text)
    {
        var match = regex.Match(text);
        if (!match.Success)
        {
            return null;
        }

        var value = match.Groups[1].Value.Replace(',', '.');
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }
}
