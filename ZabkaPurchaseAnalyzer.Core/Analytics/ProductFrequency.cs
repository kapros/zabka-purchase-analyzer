namespace ZabkaPurchaseAnalyzer.Core.Analytics;

using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Implements product frequency ranking queries against the SQLite database.
/// </summary>
public sealed class ProductFrequency : IProductFrequency
{
    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductFrequency"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    public ProductFrequency(string connectionString)
    {
        _connectionString = SqliteConnectionHelpers.NormalizeConnectionString(connectionString);
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<ProductRank>, DatabaseError> GetTopProducts(int limit, DateTimeOffset? from = null, DateTimeOffset? to = null)
        => GetProducts(limit, descending: true, from, to);

    /// <inheritdoc/>
    public Result<IReadOnlyList<ProductRank>, DatabaseError> GetLeastProducts(int limit, DateTimeOffset? from = null, DateTimeOffset? to = null)
        => GetProducts(limit, descending: false, from, to);

    private Result<IReadOnlyList<ProductRank>, DatabaseError> GetProducts(int limit, bool descending, DateTimeOffset? from, DateTimeOffset? to)
    {
        if (limit <= 0)
        {
            return Result<IReadOnlyList<ProductRank>, DatabaseError>.Success(new List<ProductRank>());
        }

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            var whereClause = SqliteConnectionHelpers.BuildTimestampRangeWhereClause(
                command,
                "r.sale_timestamp",
                from,
                to);

            command.CommandText = $@"
                SELECT MIN(li.name) AS product_name, SUM(li.quantity) AS total_quantity
                FROM line_items li
                INNER JOIN receipts r ON r.id = li.receipt_id{whereClause}
                GROUP BY li.name COLLATE NOCASE
                ORDER BY total_quantity {(descending ? "DESC" : "ASC")}, product_name ASC
                LIMIT @limit";

            command.Parameters.AddWithValue("@limit", limit);

            var products = new List<ProductRank>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                products.Add(new ProductRank(
                    ProductName: reader["product_name"]!.ToString()!,
                    TotalQuantity: Convert.ToDecimal(reader["total_quantity"]!)));
            }

            return Result<IReadOnlyList<ProductRank>, DatabaseError>.Success(products);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<ProductRank>, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error computing product frequency: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }
}
