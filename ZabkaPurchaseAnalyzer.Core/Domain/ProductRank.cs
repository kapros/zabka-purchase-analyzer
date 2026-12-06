namespace ZabkaPurchaseAnalyzer.Core.Domain;

/// <summary>
/// Represents a product ranking based on purchase frequency.
/// </summary>
/// <param name="ProductName">The name of the product.</param>
/// <param name="TotalQuantity">The total quantity purchased.</param>
public record ProductRank(
    string ProductName,
    decimal TotalQuantity
);