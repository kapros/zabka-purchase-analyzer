namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

using System.Threading;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;

/// <summary>
/// Integration tests for database initialization and CRUD operations.
/// Covers requirements 9.1, 9.2, 9.3, 3.1, 3.3, 6.3
/// </summary>
public class DatabaseIntegrationTests : IDisposable
{
    private readonly List<string> _dbPaths = new();
    private readonly object _lock = new();

    /// <summary>
    /// Cleanup all test database files.
    /// </summary>
    ~DatabaseIntegrationTests()
    {
        Dispose();
    }

    private void DeleteDatabaseFile(string dbPath)
    {
        lock (_lock)
        {
            // Give SQLite some time to release file locks
            Thread.Sleep(100);
            try
            {
                if (File.Exists(dbPath))
                {
                    File.Delete(dbPath);
                }
            }
            catch (IOException)
            {
                // File still in use, wait and retry
                Thread.Sleep(1000);
                try
                {
                    if (File.Exists(dbPath))
                    {
                        File.Delete(dbPath);
                    }
                }
                catch
                {
                    // File still in use, skip deletion (will be cleaned up by OS)
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Access denied, skip deletion
            }
        }
    }

    private string CreateTestDatabasePath(string prefix)
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"{prefix}-{Guid.NewGuid()}.db");
        _dbPaths.Add(dbPath);
        return dbPath;
    }

    public void Dispose()
    {
        foreach (var dbPath in _dbPaths)
        {
            DeleteDatabaseFile(dbPath);
        }
        _dbPaths.Clear();
        GC.SuppressFinalize(this);
    }

    #region Database Initialization Tests

    [Fact]
    public void Initialize_CreateDatabase_WithInMemoryConnection_ShouldSucceed()
    {
        // Arrange
        var connectionString = "Data Source=:memory:";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue("database initialization should succeed");
    }

    [Fact]
    public void Initialize_CreateDatabase_WithFileConnection_ShouldSucceed()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("init-test");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue("database initialization should succeed");
        File.Exists(dbPath).Should().BeTrue("database file should be created");
    }

    [Fact]
    public void Initialize_CreateDatabase_WhenDirectoryDoesNotExist_ShouldCreateDirectory()
    {
        // Arrange
        var tempDir = Path.Combine(Directory.GetCurrentDirectory(), $"test-dir-{Guid.NewGuid()}");
        var dbPath = Path.Combine(tempDir, $"test-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue("database initialization should succeed");
        Directory.Exists(tempDir).Should().BeTrue("directory should be created");
        File.Exists(dbPath).Should().BeTrue("database file should be created");
        
        // Note: We skip cleanup here to avoid file lock issues with SQLite
        // The temp directory and its files will be cleaned up by the OS automatically
    }

    [Fact]
    public void Initialize_CreateAllTables_ShouldCreateAllRequiredTables()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("tables-test");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var tableNames = new[] { "receipts", "line_items", "discounts", "nutrition_records", "scraper_state" };
        foreach (var tableName in tableNames)
        {
            var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name=@name";
            command.Parameters.AddWithValue("@name", tableName);
            var reader = command.ExecuteReader();
            reader.Read().Should().BeTrue($"Table {tableName} should exist");
        }
    }

    [Fact]
    public void Initialize_CreateIndexes_ShouldCreateRequiredIndexes()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("indexes-test");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        // Check for idx_receipts_timestamp index
        using var command1 = connection.CreateCommand();
        command1.CommandText = "SELECT name FROM sqlite_master WHERE type='index' AND name='idx_receipts_timestamp'";
        using var reader1 = command1.ExecuteReader();
        reader1.Read().Should().BeTrue("Index idx_receipts_timestamp should exist");

        // Check for idx_line_items_name index
        using var command2 = connection.CreateCommand();
        command2.CommandText = "SELECT name FROM sqlite_master WHERE type='index' AND name='idx_line_items_name'";
        using var reader2 = command2.ExecuteReader();
        reader2.Read().Should().BeTrue("Index idx_line_items_name should exist");

        // Verify the index uses NOCASE collation
        using var command3 = connection.CreateCommand();
        command3.CommandText = "SELECT sql FROM sqlite_master WHERE type='index' AND name='idx_line_items_name'";
        using var reader3 = command3.ExecuteReader();
        reader3.Read().Should().BeTrue();
        var sql = reader3.GetString(0);
        sql.Should().Contain("COLLATE NOCASE", "index should use NOCASE collation");
    }

    [Fact]
    public void Initialize_InitializeScraperState_ShouldInsertDefaultState()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("state-test");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM scraper_state WHERE key = 'last_pulled_timestamp'";
        var resultValue = command.ExecuteScalar();

        resultValue.Should().NotBeNull();
        resultValue.ToString().Should().Be("0");
    }

    [Fact]
    public void Initialize_Idempotent_WhenCalledMultipleTimes_ShouldSucceed()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("idempotent-test");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result1 = initializer.Initialize(connectionString);
        var result2 = initializer.Initialize(connectionString);
        var result3 = initializer.Initialize(connectionString);

        // Assert
        result1.IsOk.Should().BeTrue();
        result2.IsOk.Should().BeTrue();
        result3.IsOk.Should().BeTrue();
    }

    [Fact]
    public void Initialize_InvalidDatabasePath_ShouldReturnError()
    {
        // Arrange
        var invalidConnectionString = "Data Source=\\invalid\\path\\with<invalid>chars.db";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(invalidConnectionString);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<DatabaseError>();
        result.Error!.Message.Should().Contain("Failed to initialize database");
    }

    #endregion

    #region Receipt Repository CRUD Tests

    [Fact]
    public void ReceiptRepository_Exists_WhenReceiptExists_ShouldReturnTrue()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-exists");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        repository.Insert(receipt).IsOk.Should().BeTrue();

        // Act
        var result = repository.Exists(12345, "STORE001");

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok.Should().BeTrue();
    }

    [Fact]
    public void ReceiptRepository_Exists_WhenReceiptDoesNotExist_ShouldReturnFalse()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-notexists");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        // Act
        var result = repository.Exists(99999, "STORE999");

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok.Should().BeFalse();
    }

    [Fact]
    public void ReceiptRepository_Exists_SameDocumentDifferentStore_ShouldReturnFalse()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-diff-store");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        repository.Insert(receipt).IsOk.Should().BeTrue();

        // Act - same document number, different store
        var result = repository.Exists(12345, "STORE002");

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok.Should().BeFalse();
    }

    [Fact]
    public void ReceiptRepository_Insert_WhenReceiptDoesNotExist_ShouldInsertSuccessfully()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-insert");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        // Act
        var result = repository.Insert(receipt);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify insertion
        var existsResult = repository.Exists(12345, "STORE001");
        existsResult.IsOk.Should().BeTrue();
        existsResult.Ok.Should().BeTrue();
    }

    [Fact]
    public void ReceiptRepository_Insert_WithLineItemsAndDiscounts_ShouldInsertAllRelatedData()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-full");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 8500,
            LineItems: new List<LineItem>
            {
                new(
                    Name: "Chleb",
                    Quantity: 2m,
                    UnitPriceGrosz: 1500,
                    GrossTotalGrosz: 3000,
                    UnitOfMeasure: "szt",
                    VatRateId: "B"
                ),
                new(
                    Name: "Mleko",
                    Quantity: 1m,
                    UnitPriceGrosz: 2500,
                    GrossTotalGrosz: 2500,
                    UnitOfMeasure: "l",
                    VatRateId: "B"
                )
            },
            Discounts: new List<Discount>
            {
                new(ProductName: "Chleb", AmountGrosz: 500)
            }
        );

        // Act
        var result = repository.Insert(receipt);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify all data was inserted
        var allReceipts = repository.GetAll();
        allReceipts.IsOk.Should().BeTrue();
        allReceipts.Ok!.Count.Should().Be(1);

        var insertedReceipt = allReceipts.Ok![0];
        insertedReceipt.DocumentNumber.Should().Be(12345);
        insertedReceipt.LineItems.Count.Should().Be(2);
        insertedReceipt.Discounts.Count.Should().Be(1);
    }

    [Fact]
    public void ReceiptRepository_Insert_WhenReceiptAlreadyExists_ShouldReturnError()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-duplicate");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        // Insert the receipt first time
        repository.Insert(receipt).IsOk.Should().BeTrue();

        // Act - Try to insert the same receipt again
        var result = repository.Insert(receipt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<DatabaseError>();
        var dbError = (DatabaseError)result.Error!;
        dbError.Message.Should().Contain("already exists");
    }

    [Fact]
    public void ReceiptRepository_GetAll_WhenNoReceipts_ShouldReturnEmptyList()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-empty");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        // Act
        var result = repository.GetAll();

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().BeEmpty();
    }

    [Fact]
    public void ReceiptRepository_GetAll_WithMultipleReceipts_ShouldReturnAllReceipts()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-multiple");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt1 = new Receipt(
            DocumentNumber: 11111,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 10, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 3000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        var receipt2 = new Receipt(
            DocumentNumber: 22222,
            StoreId: "STORE002",
            SaleTimestamp: new DateTimeOffset(2024, 1, 20, 14, 0, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        repository.Insert(receipt1).IsOk.Should().BeTrue();
        repository.Insert(receipt2).IsOk.Should().BeTrue();

        // Act
        var result = repository.GetAll();

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Count.Should().Be(2);
        result.Ok!.Select(r => r.DocumentNumber).Should().Contain([11111, 22222]);
    }

    [Fact]
    public void ReceiptRepository_GetByDateRange_WithMatchingReceipts_ShouldReturnFilteredReceipts()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-daterange");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt1 = new Receipt(
            DocumentNumber: 11111,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 10, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 3000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        var receipt2 = new Receipt(
            DocumentNumber: 22222,
            StoreId: "STORE002",
            SaleTimestamp: new DateTimeOffset(2024, 1, 20, 14, 0, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        var receipt3 = new Receipt(
            DocumentNumber: 33333,
            StoreId: "STORE003",
            SaleTimestamp: new DateTimeOffset(2024, 2, 5, 9, 0, 0, TimeSpan.Zero),
            TotalGrosz: 7000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        repository.Insert(receipt1).IsOk.Should().BeTrue();
        repository.Insert(receipt2).IsOk.Should().BeTrue();
        repository.Insert(receipt3).IsOk.Should().BeTrue();

        // Define date range: Jan 15 - Jan 25, 2024
        var from = new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2024, 1, 25, 23, 59, 59, TimeSpan.Zero);

        // Act
        var result = repository.GetByDateRange(from, to);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Count.Should().Be(1);
        result.Ok![0].DocumentNumber.Should().Be(22222);
    }

    [Fact]
    public void ReceiptRepository_GetByDateRange_WithNoMatchingReceipts_ShouldReturnEmptyList()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("repo-daterange-empty");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt1 = new Receipt(
            DocumentNumber: 11111,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 10, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 3000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        repository.Insert(receipt1).IsOk.Should().BeTrue();

        // Define date range with no matching receipts
        var from = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2024, 2, 28, 23, 59, 59, TimeSpan.Zero);

        // Act
        var result = repository.GetByDateRange(from, to);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().BeEmpty();
    }

    #endregion

    #region Nutrition Repository Tests

    [Fact]
    public void NutritionRepository_Get_WhenRecordExists_ShouldReturnRecord()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("nutr-get");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new NutritionRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var record = new NutritionRecord(
            ProductName: "Chleb",
            EnergyKcal: 265,
            ProteinGrams: 9m,
            FatGrams: 3.2m,
            CarbohydratesGrams: 49m,
            SaltGrams: 1.5m
        );

        repository.Upsert(record).IsOk.Should().BeTrue();

        // Act
        var result = repository.Get("Chleb");

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.ProductName.Should().Be("Chleb");
        result.Ok!.EnergyKcal.Should().Be(265);
    }

    [Fact]
    public void NutritionRepository_Get_WhenRecordDoesNotExist_ShouldReturnNotFoundError()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("nutr-notexists");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new NutritionRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        // Act
        var result = repository.Get("NonExistentProduct");

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public void NutritionRepository_Upsert_WhenRecordExists_ShouldUpdateRecord()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("nutr-upsert");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new NutritionRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var record1 = new NutritionRecord(
            ProductName: "Chleb",
            EnergyKcal: 265,
            ProteinGrams: 9m,
            FatGrams: 3.2m,
            CarbohydratesGrams: 49m,
            SaltGrams: 1.5m
        );

        repository.Upsert(record1).IsOk.Should().BeTrue();

        // Update the record
        var record2 = new NutritionRecord(
            ProductName: "Chleb",
            EnergyKcal: 270,
            ProteinGrams: 9.5m,
            FatGrams: 3.0m,
            CarbohydratesGrams: 50m,
            SaltGrams: 1.3m
        );

        // Act
        var result = repository.Upsert(record2);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify update
        var getResult = repository.Get("Chleb");
        getResult.IsOk.Should().BeTrue();
        getResult.Ok!.EnergyKcal.Should().Be(270);
        getResult.Ok!.ProteinGrams.Should().Be(9.5m);
    }

    [Fact]
    public void NutritionRepository_Upsert_WhenRecordDoesNotExist_ShouldInsertRecord()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("nutr-insert");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new NutritionRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var record = new NutritionRecord(
            ProductName: "Mleko",
            EnergyKcal: 42,
            ProteinGrams: 3.4m,
            FatGrams: 1.0m,
            CarbohydratesGrams: 5.0m,
            SaltGrams: 0.1m
        );

        // Act
        var result = repository.Upsert(record);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify insertion
        var getResult = repository.Get("Mleko");
        getResult.IsOk.Should().BeTrue();
        getResult.Ok!.ProductName.Should().Be("Mleko");
    }

    [Fact]
    public void ReceiptRepository_Insert_WithInvalidDatabasePath_ShouldReturnError()
    {
        // Arrange
        var invalidConnectionString = "Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db";
        var repository = new ReceiptRepository(invalidConnectionString);

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        // Act
        var result = repository.Insert(receipt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<DatabaseError>();
    }

    [Fact]
    public void NutritionRepository_Upsert_WithInvalidDatabasePath_ShouldReturnError()
    {
        // Arrange
        var invalidConnectionString = "Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db";
        var repository = new NutritionRepository(invalidConnectionString);

        var record = new NutritionRecord(
            ProductName: "TestProduct",
            EnergyKcal: 100,
            ProteinGrams: 10m,
            FatGrams: 5m,
            CarbohydratesGrams: 20m,
            SaltGrams: 0.5m
        );

        // Act
        var result = repository.Upsert(record);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ValidationError>();
    }

    #endregion

    #region Combined Tests (Receipt + Nutrition)

    [Fact]
    public void CombinedOperations_ReceiptAndNutrition_WithinSameDatabase_ShouldWorkIndependently()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("combined");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var receiptRepo = new ReceiptRepository(connectionString);
        var nutritionRepo = new NutritionRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>
            {
                new(
                    Name: "Chleb",
                    Quantity: 2m,
                    UnitPriceGrosz: 1500,
                    GrossTotalGrosz: 3000,
                    UnitOfMeasure: "szt",
                    VatRateId: "B"
                )
            },
            Discounts: new List<Discount>()
        );

        var nutritionRecord = new NutritionRecord(
            ProductName: "Chleb",
            EnergyKcal: 265,
            ProteinGrams: 9m,
            FatGrams: 3.2m,
            CarbohydratesGrams: 49m,
            SaltGrams: 1.5m
        );

        // Act - Insert receipt and nutrition record
        var receiptResult = receiptRepo.Insert(receipt);
        var nutritionResult = nutritionRepo.Upsert(nutritionRecord);

        // Assert
        receiptResult.IsOk.Should().BeTrue();
        nutritionResult.IsOk.Should().BeTrue();

        // Verify both operations worked
        var existsResult = receiptRepo.Exists(12345, "STORE001");
        existsResult.IsOk.Should().BeTrue();
        existsResult.Ok.Should().BeTrue();

        var getNutritionResult = nutritionRepo.Get("Chleb");
        getNutritionResult.IsOk.Should().BeTrue();
        getNutritionResult.Ok!.ProductName.Should().Be("Chleb");
    }

    [Fact]
    public void TransactionRollback_WhenReceiptInsertFails_ShouldNotPartialInsert()
    {
        // Arrange
        var dbPath = CreateTestDatabasePath("rollback");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();
        var repository = new ReceiptRepository(connectionString);

        // Initialize database
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        // Insert a valid receipt
        var validReceipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );
        repository.Insert(validReceipt).IsOk.Should().BeTrue();

        // Act - Try to insert duplicate receipt
        var result = repository.Insert(validReceipt);

        // Assert
        result.IsOk.Should().BeFalse();

        // Verify only one receipt exists (no partial insert)
        var allReceipts = repository.GetAll();
        allReceipts.IsOk.Should().BeTrue();
        allReceipts.Ok!.Count.Should().Be(1);
    }

    #endregion
}
