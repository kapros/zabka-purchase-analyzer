namespace ZabkaPurchaseAnalyzer.Core.Tests;

using System.Threading;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;

public class ReceiptRepositoryTests
{
    private void DeleteDatabaseFile(string dbPath)
    {
        // Give SQLite some time to release file locks
        Thread.Sleep(100);
        try
        {
            File.Delete(dbPath);
        }
        catch (IOException)
        {
            // File still in use, wait and retry
            Thread.Sleep(1000);
            try
            {
                File.Delete(dbPath);
            }
            catch
            {
                // File still in use, skip deletion (will be cleaned up by OS)
            }
        }
    }

    [Fact]
    public void Exists_WhenReceiptExists_ShouldReturnTrue()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-exists-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

        // Insert a test receipt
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

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void Exists_WhenReceiptDoesNotExist_ShouldReturnFalse()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-notexists-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

        // Act
        var result = repository.Exists(99999, "STORE999");

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok.Should().BeFalse();

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void Insert_WhenReceiptDoesNotExist_ShouldInsertSuccessfully()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-insert-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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
            Discounts: new List<Discount>
            {
                new(ProductName: "Chleb", AmountGrosz: 500)
            }
        );

        // Act
        var result = repository.Insert(receipt);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify the receipt was inserted
        var existsResult = repository.Exists(12345, "STORE001");
        existsResult.IsOk.Should().BeTrue();
        existsResult.Ok.Should().BeTrue();

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void Insert_WhenReceiptAlreadyExists_ShouldReturnDatabaseError()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-duplicate-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void Insert_WithLineItemsAndDiscounts_ShouldInsertAllRelatedData()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-full-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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

        // Verify line items were inserted
        var allReceipts = repository.GetAll();
        allReceipts.IsOk.Should().BeTrue($"GetAll should succeed, but got error: {allReceipts.Error?.Message}");
        allReceipts.Ok!.Count.Should().Be(1);
        
        var insertedReceipt = allReceipts.Ok![0];
        insertedReceipt.DocumentNumber.Should().Be(12345);
        insertedReceipt.LineItems.Count.Should().Be(2);
        insertedReceipt.LineItems[0].Name.Should().Be("Chleb");
        insertedReceipt.LineItems[1].Name.Should().Be("Mleko");
        insertedReceipt.Discounts.Count.Should().Be(1);
        insertedReceipt.Discounts[0].ProductName.Should().Be("Chleb");

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void GetAll_WhenNoReceipts_ShouldReturnEmptyList()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-empty-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

        // Act
        var result = repository.GetAll();

        // Assert
        result.IsOk.Should().BeTrue($"GetAll should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().BeEmpty();

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void GetAll_WithMultipleReceipts_ShouldReturnAllReceipts()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-multiple-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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
        result.IsOk.Should().BeTrue($"GetAll should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Count.Should().Be(2);
        result.Ok!.Select(r => r.DocumentNumber).Should().Contain([11111, 22222]);

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void GetByDateRange_WithMatchingReceipts_ShouldReturnFilteredReceipts()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-daterange-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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
        result.IsOk.Should().BeTrue($"GetByDateRange should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Count.Should().Be(1);
        result.Ok![0].DocumentNumber.Should().Be(22222);

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void GetByDateRange_WithNoMatchingReceipts_ShouldReturnEmptyList()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-daterange-empty-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void Insert_WithInvalidDatabasePath_ShouldReturnDatabaseError()
    {
        // Arrange - Use a completely invalid path that will fail during Open()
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
    public void Exists_WithSameDocumentNumberDifferentStore_ShouldReturnFalse()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-different-store-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void Exists_WithDifferentDocumentNumberSameStore_ShouldReturnFalse()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-different-doc-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

        var receipt = new Receipt(
            DocumentNumber: 12345,
            StoreId: "STORE001",
            SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>()
        );

        repository.Insert(receipt).IsOk.Should().BeTrue();

        // Act - different document number, same store
        var result = repository.Exists(99999, "STORE001");

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok.Should().BeFalse();

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }

    [Fact]
    public void GetAll_WithReceiptsIncludingLineItemsAndDiscounts_ShouldReturnCompleteReceipts()
    {
        // Arrange
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-repo-full-data-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        
        // Initialize database
        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);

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

        repository.Insert(receipt).IsOk.Should().BeTrue();

        // Act
        var result = repository.GetAll();

        // Assert
        result.IsOk.Should().BeTrue($"GetAll should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Count.Should().Be(1);
        
        var insertedReceipt = result.Ok![0];
        insertedReceipt.DocumentNumber.Should().Be(12345);
        insertedReceipt.StoreId.Should().Be("STORE001");
        insertedReceipt.TotalGrosz.Should().Be(8500);
        insertedReceipt.LineItems.Count.Should().Be(2);
        insertedReceipt.LineItems[0].Name.Should().Be("Chleb");
        insertedReceipt.LineItems[0].Quantity.Should().Be(2m);
        insertedReceipt.LineItems[0].UnitPriceGrosz.Should().Be(1500);
        insertedReceipt.LineItems[0].GrossTotalGrosz.Should().Be(3000);
        insertedReceipt.LineItems[0].UnitOfMeasure.Should().Be("szt");
        insertedReceipt.LineItems[0].VatRateId.Should().Be("B");
        insertedReceipt.LineItems[1].Name.Should().Be("Mleko");
        insertedReceipt.LineItems[1].Quantity.Should().Be(1m);
        insertedReceipt.LineItems[1].UnitPriceGrosz.Should().Be(2500);
        insertedReceipt.LineItems[1].GrossTotalGrosz.Should().Be(2500);
        insertedReceipt.LineItems[1].UnitOfMeasure.Should().Be("l");
        insertedReceipt.LineItems[1].VatRateId.Should().Be("B");
        insertedReceipt.Discounts.Count.Should().Be(1);
        insertedReceipt.Discounts[0].ProductName.Should().Be("Chleb");
        insertedReceipt.Discounts[0].AmountGrosz.Should().Be(500);

        // Cleanup
        DeleteDatabaseFile(dbPath);
    }
}
