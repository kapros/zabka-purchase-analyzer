namespace ZabkaPurchaseAnalyzer.Core.Domain;

/// <summary>
/// Represents a line item on a receipt.
/// </summary>
/// <param name="Name">The name of the product.</param>
/// <param name="Quantity">The quantity purchased.</param>
/// <param name="UnitPriceGrosz">The unit price in grosz.</param>
/// <param name="GrossTotalGrosz">The total price in grosz.</param>
/// <param name="UnitOfMeasure">The unit of measure (e.g., "kg", "szt").</param>
/// <param name="VatRateId">The VAT rate identifier.</param>
public record LineItem(
    string Name,
    decimal Quantity,
    int UnitPriceGrosz,
    int GrossTotalGrosz,
    string UnitOfMeasure,
    string VatRateId
);