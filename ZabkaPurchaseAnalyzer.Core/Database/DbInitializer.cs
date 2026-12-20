namespace ZabkaPurchaseAnalyzer.Core.Database;

using System.Threading;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Implements database initialization for SQLite, creating tables and indexes if they do not already exist.
/// </summary>
public sealed class DbInitializer : IDbInitializer
{
    private readonly object _lock = new();

    /// <summary>
    /// Initializes the database by creating all required tables and indexes if they do not already exist.
    /// </summary>
    /// <param name="connectionString">The SQLite database connection string.</param>
    /// <returns>A result indicating success or a database error.</returns>
    public Result<Unit, DatabaseError> Initialize(string connectionString)
    {
        lock (_lock)
        {
            try
            {
                // Ensure the database directory exists
                var dbPath = GetDatabasePath(connectionString);
                var directory = Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Use ReadWriteCreate mode to ensure the database is created properly
                var builder = new SqliteConnectionStringBuilder(connectionString);
                var modifiedConnectionString = $"Data Source={dbPath};Mode=ReadWriteCreate;Cache=Shared";

                // Apply the schema using a new connection
                ApplySchema(modifiedConnectionString);

                return Result<Unit, DatabaseError>.Success(Unit.Default);
            }
            catch (Exception ex)
            {
                return Result<Unit, DatabaseError>.Fail(new DatabaseError(
                    Message: $"Failed to initialize database: {ex.Message}",
                    InnerError: ex.ToString()
                ));
            }
        }
    }

    private static string GetDatabasePath(string connectionString)
    {
        // Parse the connection string to extract the database file path
        var builder = new SqliteConnectionStringBuilder(connectionString);
        return builder.DataSource;
    }

    private void ApplySchema(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;

        command.CommandText = @"

-- Receipts
CREATE TABLE IF NOT EXISTS receipts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    document_number INTEGER NOT NULL,
    store_id TEXT NOT NULL,
    sale_timestamp TEXT NOT NULL,
    total_grosz INTEGER NOT NULL,
    UNIQUE(document_number, store_id)
);

CREATE INDEX IF NOT EXISTS idx_receipts_timestamp ON receipts(sale_timestamp);

-- Line items
CREATE TABLE IF NOT EXISTS line_items (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    receipt_id INTEGER NOT NULL,
    name TEXT NOT NULL,
    quantity REAL NOT NULL,
    unit_price_grosz INTEGER NOT NULL,
    gross_total_grosz INTEGER NOT NULL,
    unit_of_measure TEXT NOT NULL,
    vat_rate_id TEXT NOT NULL,
    FOREIGN KEY (receipt_id) REFERENCES receipts(id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_line_items_name ON line_items(name COLLATE NOCASE);

-- Discounts
CREATE TABLE IF NOT EXISTS discounts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    receipt_id INTEGER NOT NULL,
    product_name TEXT NOT NULL,
    amount_grosz INTEGER NOT NULL,
    FOREIGN KEY (receipt_id) REFERENCES receipts(id) ON DELETE CASCADE
);

-- Nutrition records
CREATE TABLE IF NOT EXISTS nutrition_records (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    product_name TEXT NOT NULL UNIQUE,
    energy_kcal INTEGER NOT NULL,
    protein_grams REAL NOT NULL,
    fat_grams REAL NOT NULL,
    carbohydrates_grams REAL NOT NULL,
    salt_grams REAL NOT NULL,
    is_trusted INTEGER NOT NULL DEFAULT 0
);

-- Scraper state
CREATE TABLE IF NOT EXISTS scraper_state (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);

-- Insert default last_pulled_timestamp if not exists
INSERT OR IGNORE INTO scraper_state (key, value)
VALUES ('last_pulled_timestamp', '0');
";

        command.ExecuteNonQuery();
        transaction.Commit();

        // Migration: add is_trusted column to existing nutrition_records tables
        // that were created before the column existed.
        MigrateNutritionRecordsSchema(connection);

        // Close the connection explicitly to release file locks
        connection.Close();
        
        // Force garbage collection to ensure finalizers run
        GC.Collect();
        GC.WaitForPendingFinalizers();
        
        // Small delay to allow file locks to be released
        Thread.Sleep(100);
    }

    private static void MigrateNutritionRecordsSchema(SqliteConnection connection)
    {
        var hasColumn = false;
        using (var pragmaCommand = connection.CreateCommand())
        {
            pragmaCommand.CommandText = "PRAGMA table_info(nutrition_records)";
            using var reader = pragmaCommand.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "is_trusted", StringComparison.OrdinalIgnoreCase))
                {
                    hasColumn = true;
                    break;
                }
            }
        }

        if (!hasColumn)
        {
            using var alterCommand = connection.CreateCommand();
            alterCommand.CommandText = "ALTER TABLE nutrition_records ADD COLUMN is_trusted INTEGER NOT NULL DEFAULT 0";
            alterCommand.ExecuteNonQuery();
        }
    }
}
