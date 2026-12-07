namespace ZabkaPurchaseAnalyzer.Core;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Repository interface for nutrition data access operations.
/// </summary>
public interface INutritionRepository
{
    /// <summary>
    /// Retrieves a nutrition record by product name.
    /// </summary>
    /// <param name="productName">The product name to search for.</param>
    /// <returns>A result containing the nutrition record or a not-found error.</returns>
    Result<NutritionRecord, NotFoundError> Get(string productName);

    /// <summary>
    /// Inserts or updates a nutrition record.
    /// </summary>
    /// <param name="record">The nutrition record to upsert.</param>
    /// <returns>A result indicating success or a validation error.</returns>
    Result<Unit, ValidationError> Upsert(NutritionRecord record);

    /// <summary>
    /// Retrieves all nutrition records from the database.
    /// </summary>
    /// <returns>A result containing all nutrition records or a database error.</returns>
    Result<IReadOnlyList<NutritionRecord>, DatabaseError> GetAll();
}
