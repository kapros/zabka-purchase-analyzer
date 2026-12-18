namespace ZabkaPurchaseAnalyzer.Core.Tests.Analytics;

using System.Threading;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;

public class ProductFrequencyTests
{
    private static void DeleteDatabaseFile(string dbPath)
    {
        Thread.Sleep(100);
        try
        {
            File.Delete(dbPath);
        }
        catch (IOException)
        {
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

    private static (string DbPath, string ConnectionString, IReceiptRepository Repository) CreateRepository()
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-analytics-product-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";

        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        return (dbPath, connectionString, new ReceiptRepository(connectionString));
    }

    private static void InsertReceipt(
        IReceiptRepository repository,
        long documentNumber,
        params LineItem[] lineItems)
        => InsertReceipt(
            repository,
            documentNumber,
            new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero).AddMinutes(documentNumber),
            lineItems);

    private static void InsertReceipt(
        IReceiptRepository repository,
        long documentNumber,
        DateTimeOffset saleTimestamp,
        params LineItem[] lineItems)
    {
        var receipt = new Receipt(
            DocumentNumber: documentNumber,
            StoreId: "STORE001",
            SaleTimestamp: saleTimestamp,
            TotalGrosz: lineItems.Sum(item => item.GrossTotalGrosz),
            LineItems: lineItems,
            Discounts: new List<Discount>());

        repository.Insert(receipt).IsOk.Should().BeTrue();
    }

    private static LineItem Item(string name, decimal quantity)
        => new(
            Name: name,
            Quantity: quantity,
            UnitPriceGrosz: 100,
            GrossTotalGrosz: 100,
            UnitOfMeasure: "szt",
            VatRateId: "B");

    [Fact]
    public void GetTopProducts_ShouldOrderByTotalQuantityDescending()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, Item("Chleb", 2m), Item("Mleko", 1m));
        InsertReceipt(context.Repository, 2, Item("Chleb", 3m), Item("Maslo", 10m));

        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetTopProducts(10);

        // Assert
        result.IsOk.Should().BeTrue($"GetTopProducts should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(3);
        result.Ok![0].Should().Be(new ProductRank("Maslo", 10m));
        result.Ok![1].Should().Be(new ProductRank("Chleb", 5m));
        result.Ok![2].Should().Be(new ProductRank("Mleko", 1m));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetTopProducts_WithLimit_ShouldReturnAtMostLimit()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, Item("Chleb", 2m), Item("Mleko", 1m), Item("Maslo", 10m));

        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetTopProducts(2);

        // Assert
        result.IsOk.Should().BeTrue($"GetTopProducts should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(2);
        result.Ok![0].Should().Be(new ProductRank("Maslo", 10m));
        result.Ok![1].Should().Be(new ProductRank("Chleb", 2m));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetLeastProducts_ShouldOrderByTotalQuantityAscending()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, Item("Chleb", 2m), Item("Mleko", 1m));
        InsertReceipt(context.Repository, 2, Item("Chleb", 3m), Item("Maslo", 10m));

        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetLeastProducts(10);

        // Assert
        result.IsOk.Should().BeTrue($"GetLeastProducts should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(3);
        result.Ok![0].Should().Be(new ProductRank("Mleko", 1m));
        result.Ok![1].Should().Be(new ProductRank("Chleb", 5m));
        result.Ok![2].Should().Be(new ProductRank("Maslo", 10m));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetLeastProducts_WithLimit_ShouldReturnAtMostLimit()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, Item("Chleb", 2m), Item("Mleko", 1m), Item("Maslo", 10m));

        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetLeastProducts(2);

        // Assert
        result.IsOk.Should().BeTrue($"GetLeastProducts should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(2);
        result.Ok![0].Should().Be(new ProductRank("Mleko", 1m));
        result.Ok![1].Should().Be(new ProductRank("Chleb", 2m));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetTopProducts_ShouldGroupProductNamesCaseInsensitively()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, Item("Chleb", 2m));
        InsertReceipt(context.Repository, 2, Item("chleb", 3m));

        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetTopProducts(10);

        // Assert
        result.IsOk.Should().BeTrue($"GetTopProducts should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(1);
        result.Ok![0].ProductName.Should().Be("Chleb");
        result.Ok![0].TotalQuantity.Should().Be(5m);

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetTopProducts_WhenNoLineItems_ShouldReturnEmpty()
    {
        // Arrange
        var context = CreateRepository();
        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetTopProducts(10);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().BeEmpty();

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetTopProducts_WithZeroLimit_ShouldReturnEmpty()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, Item("Chleb", 2m));

        var frequency = new ProductFrequency(context.ConnectionString);

        // Act
        var result = frequency.GetTopProducts(0);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().BeEmpty();

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetTopProducts_WithInvalidDatabasePath_ShouldReturnDatabaseError()
    {
        // Arrange
        var frequency = new ProductFrequency("Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db");

        // Act
        var result = frequency.GetTopProducts(10);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<DatabaseError>();
    }

    [Fact]
    public void GetTopProducts_WithDateRange_ShouldFilterByReceiptTimestamp()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 1, 5, 10, 0, 0, TimeSpan.Zero), Item("Chleb", 10m));
        InsertReceipt(context.Repository, 2, new DateTimeOffset(2024, 2, 10, 10, 0, 0, TimeSpan.Zero), Item("Mleko", 3m));
        InsertReceipt(context.Repository, 3, new DateTimeOffset(2024, 2, 20, 10, 0, 0, TimeSpan.Zero), Item("Mleko", 2m), Item("Kawa", 1m));

        var frequency = new ProductFrequency(context.ConnectionString);
        var from = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2024, 2, 28, 23, 59, 59, TimeSpan.Zero);

        // Act
        var result = frequency.GetTopProducts(10, from, to);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().HaveCount(2);
        result.Ok![0].Should().Be(new ProductRank("Mleko", 5m));
        result.Ok![1].Should().Be(new ProductRank("Kawa", 1m));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetLeastProducts_WithDateRange_ShouldFilterByReceiptTimestamp()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 1, 5, 10, 0, 0, TimeSpan.Zero), Item("Sok", 1m));
        InsertReceipt(context.Repository, 2, new DateTimeOffset(2024, 2, 10, 10, 0, 0, TimeSpan.Zero), Item("Mleko", 3m), Item("Kawa", 2m));

        var frequency = new ProductFrequency(context.ConnectionString);
        var from = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2024, 2, 28, 23, 59, 59, TimeSpan.Zero);

        // Act
        var result = frequency.GetLeastProducts(10, from, to);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().HaveCount(2);
        result.Ok![0].Should().Be(new ProductRank("Kawa", 2m));
        result.Ok![1].Should().Be(new ProductRank("Mleko", 3m));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }
}
