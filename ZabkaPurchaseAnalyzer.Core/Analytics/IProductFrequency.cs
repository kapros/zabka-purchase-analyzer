namespace ZabkaPurchaseAnalyzer.Core.Analytics;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Provides product frequency ranking queries based on the total purchased quantity.
/// </summary>
public interface IProductFrequency
{
    /// <summary>
    /// Returns the most frequently purchased products ordered by total quantity descending.
    /// </summary>
    /// <param name="limit">The maximum number of products to return.</param>
    /// <returns>A result containing the ranked products, or a database error.</returns>
    Result<IReadOnlyList<ProductRank>, DatabaseError> GetTopProducts(int limit);

    /// <summary>
    /// Returns the least frequently purchased products ordered by total quantity ascending.
    /// </summary>
    /// <param name="limit">The maximum number of products to return.</param>
    /// <returns>A result containing the ranked products, or a database error.</returns>
    Result<IReadOnlyList<ProductRank>, DatabaseError> GetLeastProducts(int limit);
}
