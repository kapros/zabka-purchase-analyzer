namespace ZabkaPurchaseAnalyzer.Core.Domain;

/// <summary>
/// Represents a receipt from a Żabka store.
/// </summary>
/// <param name="DocumentNumber">The unique document number of the receipt.</param>
/// <param name="StoreId">The identifier of the store where the purchase was made.</param>
/// <param name="SaleTimestamp">The timestamp when the sale occurred.</param>
/// <param name="TotalGrosz">The total amount in grosz.</param>
/// <param name="LineItems">The list of line items on the receipt.</param>
/// <param name="Discounts">The list of discounts applied to the receipt.</param>
public record Receipt(
    long DocumentNumber,
    string StoreId,
    DateTimeOffset SaleTimestamp,
    int TotalGrosz,
    IReadOnlyList<LineItem> LineItems,
    IReadOnlyList<Discount> Discounts
);