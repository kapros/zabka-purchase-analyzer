namespace ZabkaPurchaseAnalyzer.Core;

using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Repository implementation for receipt data access operations using SQLite.
/// </summary>
public sealed class ReceiptRepository : IReceiptRepository
{
    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReceiptRepository"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    public ReceiptRepository(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        // Parse the connection string to extract the database file path
        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dbPath = builder.DataSource;
        
        // Normalize the path
        var fullPath = Path.GetFullPath(dbPath);
        
        // Only try to create the directory if it's a valid local path
        try
        {
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch (IOException)
        {
            // Ignore directory creation errors - SQLite will fail on Open() with appropriate error
        }
        catch (UnauthorizedAccessException)
        {
            // Ignore access denied errors - SQLite will fail on Open() with appropriate error
        }
        
        // Modify connection string to use ReadWriteCreate mode
        _connectionString = $"Data Source={fullPath};Mode=ReadWriteCreate;Cache=Shared";
    }

    /// <inheritdoc/>
    public Result<bool, DatabaseError> Exists(long documentNumber, string storeId)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT COUNT(*) FROM receipts 
                WHERE document_number = @documentNumber AND store_id = @storeId";

            command.Parameters.AddWithValue("@documentNumber", documentNumber);
            command.Parameters.AddWithValue("@storeId", storeId);

            var count = (long)command.ExecuteScalar()!;
            return Result<bool, DatabaseError>.Success(count > 0);
        }
        catch (SqliteException ex)
        {
            return Result<bool, DatabaseError>.Fail(new DatabaseError(
                Message: $"SQLite error checking receipt existence: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
        catch (Exception ex)
        {
            return Result<bool, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error checking receipt existence: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }

    /// <inheritdoc/>
    public Result<Unit, DatabaseError> Insert(Receipt receipt)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var transaction = connection.BeginTransaction();

            // First, check if receipt exists (for duplicate detection)
            using var existsCommand = connection.CreateCommand();
            existsCommand.CommandText = @"
                SELECT id FROM receipts 
                WHERE document_number = @documentNumber AND store_id = @storeId";

            existsCommand.Parameters.AddWithValue("@documentNumber", receipt.DocumentNumber);
            existsCommand.Parameters.AddWithValue("@storeId", receipt.StoreId);

            var existingId = existsCommand.ExecuteScalar();
            if (existingId != null)
            {
                transaction.Rollback();
                return Result<Unit, DatabaseError>.Fail(new DatabaseError(
                    Message: $"Receipt with document number {receipt.DocumentNumber} and store ID {receipt.StoreId} already exists",
                    InnerError: null
                ));
            }

            // Insert the receipt
            using var receiptCommand = connection.CreateCommand();
            receiptCommand.CommandText = @"
                INSERT INTO receipts (document_number, store_id, sale_timestamp, total_grosz)
                VALUES (@documentNumber, @storeId, @saleTimestamp, @totalGrosz)";

            receiptCommand.Parameters.AddWithValue("@documentNumber", receipt.DocumentNumber);
            receiptCommand.Parameters.AddWithValue("@storeId", receipt.StoreId);
            receiptCommand.Parameters.AddWithValue("@saleTimestamp", receipt.SaleTimestamp.ToString("O"));
            receiptCommand.Parameters.AddWithValue("@totalGrosz", receipt.TotalGrosz);

            receiptCommand.ExecuteNonQuery();

            // Get the inserted receipt ID
            using var getIdCommand = connection.CreateCommand();
            getIdCommand.CommandText = "SELECT last_insert_rowid()";
            var receiptId = (long)getIdCommand.ExecuteScalar()!;

            // Insert line items
            if (receipt.LineItems.Count > 0)
            {
                using var lineItemCommand = connection.CreateCommand();
                lineItemCommand.CommandText = @"
                    INSERT INTO line_items (receipt_id, name, quantity, unit_price_grosz, 
                                            gross_total_grosz, unit_of_measure, vat_rate_id)
                    VALUES (@receiptId, @name, @quantity, @unitPriceGrosz,
                            @grossTotalGrosz, @unitOfMeasure, @vatRateId)";

                lineItemCommand.Parameters.AddWithValue("@receiptId", receiptId);
                lineItemCommand.Parameters.Add("@name", SqliteType.Text).Value = "";
                lineItemCommand.Parameters.Add("@quantity", SqliteType.Real).Value = 0m;
                lineItemCommand.Parameters.Add("@unitPriceGrosz", SqliteType.Integer).Value = 0;
                lineItemCommand.Parameters.Add("@grossTotalGrosz", SqliteType.Integer).Value = 0;
                lineItemCommand.Parameters.Add("@unitOfMeasure", SqliteType.Text).Value = "";
                lineItemCommand.Parameters.Add("@vatRateId", SqliteType.Text).Value = "";

                foreach (var lineItem in receipt.LineItems)
                {
                    lineItemCommand.Parameters["@name"].Value = lineItem.Name;
                    lineItemCommand.Parameters["@quantity"].Value = lineItem.Quantity;
                    lineItemCommand.Parameters["@unitPriceGrosz"].Value = lineItem.UnitPriceGrosz;
                    lineItemCommand.Parameters["@grossTotalGrosz"].Value = lineItem.GrossTotalGrosz;
                    lineItemCommand.Parameters["@unitOfMeasure"].Value = lineItem.UnitOfMeasure;
                    lineItemCommand.Parameters["@vatRateId"].Value = lineItem.VatRateId;

                    lineItemCommand.ExecuteNonQuery();
                }
            }

            // Insert discounts
            if (receipt.Discounts.Count > 0)
            {
                using var discountCommand = connection.CreateCommand();
                discountCommand.CommandText = @"
                    INSERT INTO discounts (receipt_id, product_name, amount_grosz)
                    VALUES (@receiptId, @productName, @amountGrosz)";

                discountCommand.Parameters.AddWithValue("@receiptId", receiptId);
                discountCommand.Parameters.Add("@productName", SqliteType.Text).Value = "";
                discountCommand.Parameters.Add("@amountGrosz", SqliteType.Integer).Value = 0;

                foreach (var discount in receipt.Discounts)
                {
                    discountCommand.Parameters["@productName"].Value = discount.ProductName;
                    discountCommand.Parameters["@amountGrosz"].Value = discount.AmountGrosz;

                    discountCommand.ExecuteNonQuery();
                }
            }

            transaction.Commit();
            return Result<Unit, DatabaseError>.Success(Unit.Default);
        }
        catch (SqliteException ex)
        {
            return Result<Unit, DatabaseError>.Fail(new DatabaseError(
                Message: $"SQLite error inserting receipt: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
        catch (Exception ex)
        {
            return Result<Unit, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error inserting receipt: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<Receipt>, DatabaseError> GetAll()
    {
        try
        {
            var receipts = new List<Receipt>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            // Get all receipts
            using var receiptCommand = connection.CreateCommand();
            receiptCommand.CommandText = @"
                SELECT id, document_number, store_id, sale_timestamp, total_grosz
                FROM receipts
                ORDER BY sale_timestamp DESC";

            using var receiptReader = receiptCommand.ExecuteReader();

            var receiptIds = new List<long>();
            while (receiptReader.Read())
            {
                var receiptId = (long)receiptReader["id"]!;
                receiptIds.Add(receiptId);

                var lineItems = GetLineItemsForReceipt(connection, receiptId);
                var discounts = GetDiscountsForReceipt(connection, receiptId);

                var receipt = new Receipt(
                    DocumentNumber: (long)receiptReader["document_number"]!,
                    StoreId: receiptReader["store_id"]!.ToString()!,
                    SaleTimestamp: DateTimeOffset.Parse(receiptReader["sale_timestamp"]!.ToString()!),
                    TotalGrosz: Convert.ToInt32(receiptReader["total_grosz"]!),
                    LineItems: lineItems,
                    Discounts: discounts
                );

                receipts.Add(receipt);
            }

            return Result<IReadOnlyList<Receipt>, DatabaseError>.Success(receipts);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<Receipt>, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error retrieving all receipts: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }

    /// <inheritdoc/>
    public Result<IReadOnlyList<Receipt>, DatabaseError> GetByDateRange(DateTimeOffset from, DateTimeOffset to)
    {
        try
        {
            var receipts = new List<Receipt>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            // Get receipts within date range
            using var receiptCommand = connection.CreateCommand();
            receiptCommand.CommandText = @"
                SELECT id, document_number, store_id, sale_timestamp, total_grosz
                FROM receipts
                WHERE sale_timestamp >= @from AND sale_timestamp <= @to
                ORDER BY sale_timestamp DESC";

            receiptCommand.Parameters.AddWithValue("@from", from.ToString("O"));
            receiptCommand.Parameters.AddWithValue("@to", to.ToString("O"));

            using var receiptReader = receiptCommand.ExecuteReader();

            while (receiptReader.Read())
            {
                var receiptId = (long)receiptReader["id"]!;

                var lineItems = GetLineItemsForReceipt(connection, receiptId);
                var discounts = GetDiscountsForReceipt(connection, receiptId);

                var receipt = new Receipt(
                    DocumentNumber: (long)receiptReader["document_number"]!,
                    StoreId: receiptReader["store_id"]!.ToString()!,
                    SaleTimestamp: DateTimeOffset.Parse(receiptReader["sale_timestamp"]!.ToString()!),
                    TotalGrosz: Convert.ToInt32(receiptReader["total_grosz"]!),
                    LineItems: lineItems,
                    Discounts: discounts
                );

                receipts.Add(receipt);
            }

            return Result<IReadOnlyList<Receipt>, DatabaseError>.Success(receipts);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<Receipt>, DatabaseError>.Fail(new DatabaseError(
                Message: $"Error retrieving receipts by date range: {ex.Message}",
                InnerError: ex.ToString()
            ));
        }
    }

    private IReadOnlyList<LineItem> GetLineItemsForReceipt(SqliteConnection connection, long receiptId)
    {
        var lineItems = new List<LineItem>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT id, name, quantity, unit_price_grosz, gross_total_grosz, unit_of_measure, vat_rate_id
            FROM line_items
            WHERE receipt_id = @receiptId";

        command.Parameters.AddWithValue("@receiptId", receiptId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var lineItem = new LineItem(
                Name: reader["name"]!.ToString()!,
                Quantity: Convert.ToDecimal(reader["quantity"]!),
                UnitPriceGrosz: Convert.ToInt32(reader["unit_price_grosz"]!),
                GrossTotalGrosz: Convert.ToInt32(reader["gross_total_grosz"]!),
                UnitOfMeasure: reader["unit_of_measure"]!.ToString()!,
                VatRateId: reader["vat_rate_id"]!.ToString()!
            );

            lineItems.Add(lineItem);
        }

        return lineItems;
    }

    private IReadOnlyList<Discount> GetDiscountsForReceipt(SqliteConnection connection, long receiptId)
    {
        var discounts = new List<Discount>();

        using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT id, product_name, amount_grosz
            FROM discounts
            WHERE receipt_id = @receiptId";

        command.Parameters.AddWithValue("@receiptId", receiptId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var discount = new Discount(
                ProductName: reader["product_name"]!.ToString()!,
                AmountGrosz: Convert.ToInt32(reader["amount_grosz"]!)
            );

            discounts.Add(discount);
        }

        return discounts;
    }
}
