namespace ZabkaPurchaseAnalyzer.Core;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Repository interface for receipt data access operations.
/// </summary>
public interface IReceiptRepository
{
    /// <summary>
    /// Checks if a receipt exists with the specified document number and store ID.
    /// </summary>
    /// <param name="documentNumber">The document number to check.</param>
    /// <param name="storeId">The store identifier to check.</param>
    /// <returns>A result indicating whether the receipt exists, a duplicate error if found, or a database error on failure.</returns>
    Result<bool, DatabaseError> Exists(long documentNumber, string storeId);

    /// <summary>
    /// Inserts a receipt along with its line items and discounts.
    /// </summary>
    /// <param name="receipt">The receipt to insert.</param>
    /// <returns>A result indicating success or a database error.</returns>
    Result<Unit, DatabaseError> Insert(Receipt receipt);

    /// <summary>
    /// Retrieves all receipts from the database.
    /// </summary>
    /// <returns>A result containing all receipts or a database error.</returns>
    Result<IReadOnlyList<Receipt>, DatabaseError> GetAll();

    /// <summary>
    /// Retrieves receipts within the specified date range.
    /// </summary>
    /// <param name="from">The start date (inclusive).</param>
    /// <param name="to">The end date (inclusive).</param>
    /// <returns>A result containing filtered receipts or a database error.</returns>
    Result<IReadOnlyList<Receipt>, DatabaseError> GetByDateRange(DateTimeOffset from, DateTimeOffset to);
}
