namespace ZabkaPurchaseAnalyzer.Core.Domain;

/// <summary>
/// Represents a discount applied to a receipt.
/// </summary>
/// <param name="ProductName">The name of the product the discount applies to.</param>
/// <param name="AmountGrosz">The discount amount in grosz.</param>
public record Discount(
    string ProductName,
    int AmountGrosz
);