namespace ZabkaPurchaseAnalyzer.Core.Tests.Analytics;

using System.Threading;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;

public class SpendAnalyticsTests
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
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-analytics-spend-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";

        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        return (dbPath, connectionString, new ReceiptRepository(connectionString));
    }

    private static void InsertReceipt(
        IReceiptRepository repository,
        long documentNumber,
        DateTimeOffset saleTimestamp,
        int totalGrosz)
    {
        var receipt = new Receipt(
            DocumentNumber: documentNumber,
            StoreId: "STORE001",
            SaleTimestamp: saleTimestamp,
            TotalGrosz: totalGrosz,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>());

        repository.Insert(receipt).IsOk.Should().BeTrue();
    }

    [Fact]
    public void GetMonthlySpend_WithReceiptsAcrossMonths_ShouldAggregateByMonth()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 1, 5, 10, 0, 0, TimeSpan.Zero), 3000);
        InsertReceipt(context.Repository, 2, new DateTimeOffset(2024, 1, 20, 12, 0, 0, TimeSpan.Zero), 5000);
        InsertReceipt(context.Repository, 3, new DateTimeOffset(2024, 2, 3, 9, 0, 0, TimeSpan.Zero), 7000);

        var analytics = new SpendAnalytics(context.ConnectionString);

        // Act
        var result = analytics.GetMonthlySpend();

        // Assert
        result.IsOk.Should().BeTrue($"GetMonthlySpend should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(2);
        result.Ok![0].Should().Be(new PeriodSpend(2024, 1, 8000, 2));
        result.Ok![1].Should().Be(new PeriodSpend(2024, 2, 7000, 1));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetMonthlySpend_WithDateRange_ShouldFilterReceipts()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 1, 5, 10, 0, 0, TimeSpan.Zero), 3000);
        InsertReceipt(context.Repository, 2, new DateTimeOffset(2024, 2, 3, 9, 0, 0, TimeSpan.Zero), 7000);

        var analytics = new SpendAnalytics(context.ConnectionString);

        var from = new DateTimeOffset(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2024, 2, 28, 23, 59, 59, TimeSpan.Zero);

        // Act
        var result = analytics.GetMonthlySpend(from, to);

        // Assert
        result.IsOk.Should().BeTrue($"GetMonthlySpend should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(1);
        result.Ok![0].Should().Be(new PeriodSpend(2024, 2, 7000, 1));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetMonthlySpend_WhenNoReceipts_ShouldReturnEmpty()
    {
        // Arrange
        var context = CreateRepository();
        var analytics = new SpendAnalytics(context.ConnectionString);

        // Act
        var result = analytics.GetMonthlySpend();

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.Should().BeEmpty();

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetWeeklySpend_WithReceiptsAcrossWeeks_ShouldAggregateByIsoWeek()
    {
        // Arrange
        var context = CreateRepository();

        // 2024-01-08 (Mon) and 2024-01-10 (Wed) are ISO week 2; 2024-01-15 (Mon) is ISO week 3.
        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 1, 8, 8, 0, 0, TimeSpan.Zero), 2000);
        InsertReceipt(context.Repository, 2, new DateTimeOffset(2024, 1, 10, 18, 0, 0, TimeSpan.Zero), 4000);
        InsertReceipt(context.Repository, 3, new DateTimeOffset(2024, 1, 15, 9, 0, 0, TimeSpan.Zero), 6000);

        var analytics = new SpendAnalytics(context.ConnectionString);

        // Act
        var result = analytics.GetWeeklySpend();

        // Assert
        result.IsOk.Should().BeTrue($"GetWeeklySpend should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(2);
        result.Ok![0].Should().Be(new PeriodSpend(2024, 2, 6000, 2));
        result.Ok![1].Should().Be(new PeriodSpend(2024, 3, 6000, 1));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetWeeklySpend_AtYearBoundary_ShouldUseIsoWeekYear()
    {
        // Arrange
        var context = CreateRepository();

        // 2024-12-30 is the Monday of ISO week 1 of 2025.
        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 12, 30, 10, 0, 0, TimeSpan.Zero), 4500);

        var analytics = new SpendAnalytics(context.ConnectionString);

        // Act
        var result = analytics.GetWeeklySpend();

        // Assert
        result.IsOk.Should().BeTrue($"GetWeeklySpend should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(1);
        result.Ok![0].Should().Be(new PeriodSpend(2025, 1, 4500, 1));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetWeeklySpend_WithDateRange_ShouldFilterReceipts()
    {
        // Arrange
        var context = CreateRepository();

        InsertReceipt(context.Repository, 1, new DateTimeOffset(2024, 1, 8, 8, 0, 0, TimeSpan.Zero), 2000);
        InsertReceipt(context.Repository, 2, new DateTimeOffset(2024, 1, 15, 9, 0, 0, TimeSpan.Zero), 6000);

        var analytics = new SpendAnalytics(context.ConnectionString);

        var from = new DateTimeOffset(2024, 1, 14, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2024, 1, 21, 0, 0, 0, TimeSpan.Zero);

        // Act
        var result = analytics.GetWeeklySpend(from, to);

        // Assert
        result.IsOk.Should().BeTrue($"GetWeeklySpend should succeed, but got error: {result.Error?.Message}");
        result.Ok!.Should().HaveCount(1);
        result.Ok![0].Should().Be(new PeriodSpend(2024, 3, 6000, 1));

        // Cleanup
        DeleteDatabaseFile(context.DbPath);
    }

    [Fact]
    public void GetMonthlySpend_WithInvalidDatabasePath_ShouldReturnDatabaseError()
    {
        // Arrange
        var analytics = new SpendAnalytics("Data Source=\\\\invalid\\path\\with\\invalid\\characters<>.db");

        // Act
        var result = analytics.GetMonthlySpend();

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<DatabaseError>();
    }
}
