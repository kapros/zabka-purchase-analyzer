namespace ZabkaPurchaseAnalyzer.Core.Domain;

/// <summary>
/// Represents the nutritional information for a product.
/// </summary>
/// <param name="ProductName">The name of the product.</param>
/// <param name="EnergyKcal">The energy content in kilocalories per 100g.</param>
/// <param name="ProteinGrams">The protein content in grams per 100g.</param>
/// <param name="FatGrams">The fat content in grams per 100g.</param>
/// <param name="CarbohydratesGrams">The carbohydrates content in grams per 100g.</param>
/// <param name="SaltGrams">The salt content in grams per 100g.</param>
/// <param name="IsTrusted">Whether the record has been marked as trusted (skips confirmation on future OCR scans).</param>
public record NutritionRecord(
    string ProductName,
    int EnergyKcal,
    decimal ProteinGrams,
    decimal FatGrams,
    decimal CarbohydratesGrams,
    decimal SaltGrams,
    bool IsTrusted = false
);