namespace ZabkaPurchaseAnalyzer.Core.Nutrition;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Abstraction for nutrition data storage and retrieval.
/// </summary>
/// <remarks>
/// Routing nutrition operations through this interface allows the underlying
/// storage strategy to change without affecting callers.
/// </remarks>
public interface INutritionClient
{
    /// <summary>
    /// Retrieves a nutrition record by product name.
    /// </summary>
    /// <param name="productName">The product name to search for.</param>
    /// <returns>A result containing the nutrition record or a not-found error.</returns>
    Result<NutritionRecord, NotFoundError> Get(string productName);

    /// <summary>
    /// Inserts or updates a nutrition record by product name.
    /// </summary>
    /// <param name="record">The nutrition record to upsert.</param>
    /// <returns>A result indicating success or a validation error.</returns>
    Result<Unit, ValidationError> Upsert(NutritionRecord record);
}
