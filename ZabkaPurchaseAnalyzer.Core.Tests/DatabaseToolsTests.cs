namespace ZabkaPurchaseAnalyzer.Core.Tests;

using System.Threading;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Agent;
using FluentAssertions;

public class DatabaseToolsTests
{
    private static DateOnly WarsawToday()
    {
        var warsawNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, WarsawTime.TimeZone);
        return DateOnly.FromDateTime(warsawNow.DateTime);
    }

    private static DateTimeOffset Warsaw(DateOnly date, int hour, int minute)
    {
        var offset = WarsawTime.TimeZone.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue));
        return new DateTimeOffset(date.Year, date.Month, date.Day, hour, minute, 0, offset);
    }

    private static Receipt ReceiptFor(int documentNumber, DateTimeOffset timestamp, int totalGrosz)
    {
        return new Receipt(
            DocumentNumber: documentNumber,
            StoreId: "STORE001",
            SaleTimestamp: timestamp,
            TotalGrosz: totalGrosz,
            LineItems: new List<LineItem>(),
            Discounts: new List<Discount>());
    }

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
                // File still in use, skip deletion (will be cleaned up by OS).
            }
        }
    }

    private static DatabaseTools BuildToolsWithReceipts(params (int DocumentNumber, DateTimeOffset Timestamp, int TotalGrosz)[] receipts)
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-tools-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";

        var initializer = new DbInitializer();
        initializer.Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);
        foreach (var (documentNumber, timestamp, totalGrosz) in receipts)
        {
            repository.Insert(ReceiptFor(documentNumber, timestamp, totalGrosz)).IsOk.Should().BeTrue();
        }

        return new DatabaseTools(repository);
    }

    [Fact]
    public void GetPurchasesByPeriod_DaysCountOne_ReturnsOnlyThatDay()
    {
        // Arrange
        var today = WarsawToday();
        var yesterday = today.AddDays(-1);
        var tools = BuildToolsWithReceipts(
            (1, Warsaw(today, 10, 0), 1000),
            (2, Warsaw(yesterday, 10, 0), 2000));

        // Act
        var result = tools.GetPurchasesByPeriod(1, "day");

        // Assert
        result.Should().Contain("1 day");
        result.Should().Contain("10.00");
        result.Should().NotContain("20.00");
    }

    [Fact]
    public void GetPurchasesByPeriod_DaysCountThree_ReturnsLastThreeDays()
    {
        // Arrange
        var today = WarsawToday();
        var tools = BuildToolsWithReceipts(
            (1, Warsaw(today, 10, 0), 1000),
            (2, Warsaw(today.AddDays(-1), 10, 0), 2000),
            (3, Warsaw(today.AddDays(-2), 10, 0), 3000),
            (4, Warsaw(today.AddDays(-3), 10, 0), 4000));

        // Act
        var result = tools.GetPurchasesByPeriod(3, "days");

        // Assert
        result.Should().Contain("3 days");
        result.Should().Contain("10.00");
        result.Should().Contain("20.00");
        result.Should().Contain("30.00");
        result.Should().NotContain("40.00");
    }

    [Fact]
    public void GetPurchasesByPeriod_WeeksCountTwo_AnchoredToMonday()
    {
        // Arrange
        var today = WarsawToday();
        var monday = MostRecentMonday(today);
        var fromMonday = monday.AddDays(-7);    // range start for 2 weeks - also a Monday
        var sundayBeforeFrom = fromMonday.AddDays(-1); // Sunday just before range start - excluded
        var furtherBack = monday.AddDays(-14);  // further back - excluded
        var tools = BuildToolsWithReceipts(
            (1, Warsaw(monday, 10, 0), 1000),     // 10.00 - included
            (2, Warsaw(fromMonday, 10, 0), 2000), // 20.00 - included
            (3, Warsaw(sundayBeforeFrom, 10, 0), 3300), // 33.00 - excluded (Sunday before range start)
            (4, Warsaw(furtherBack, 10, 0), 4400)); // 44.00 - excluded

        // Act
        var result = tools.GetPurchasesByPeriod(2, "weeks");

        // Assert
        result.Should().Contain("2 weeks");
        result.Should().Contain("10.00");
        result.Should().Contain("20.00");
        result.Should().NotContain("33.00");
        result.Should().NotContain("44.00");
    }

    [Fact]
    public void GetPurchasesByPeriod_WeeksCountOne_StartsAtThisMonday()
    {
        // Arrange
        var today = WarsawToday();
        var monday = MostRecentMonday(today);
        var fridayBefore = monday.AddDays(-3);
        var tools = BuildToolsWithReceipts(
            (1, Warsaw(monday, 10, 0), 1000),
            (2, Warsaw(fridayBefore, 10, 0), 2000));

        // Act
        var result = tools.GetPurchasesByPeriod(1, "week");

        // Assert
        result.Should().Contain("1 week");
        result.Should().Contain("10.00");
        result.Should().NotContain("20.00");
    }

    [Fact]
    public void GetPurchasesByPeriod_MonthsCountOne_AnchoredToMonday()
    {
        // Arrange
        var today = WarsawToday();
        var monday = MostRecentMonday(today);
        var fridayBefore = monday.AddDays(-3);
        var tools = BuildToolsWithReceipts(
            (1, Warsaw(monday, 10, 0), 1000),
            (2, Warsaw(fridayBefore, 10, 0), 2000));

        // Act
        var result = tools.GetPurchasesByPeriod(1, "month");

        // Assert
        result.Should().Contain("1 month");
        result.Should().Contain("10.00");
        result.Should().NotContain("20.00");
    }

    [Fact]
    public void GetPurchasesByPeriod_InvalidCount_ReturnsError()
    {
        // Arrange
        var tools = BuildToolsWithReceipts();

        // Act
        var result = tools.GetPurchasesByPeriod(0, "day");

        // Assert
        result.Should().Contain("Invalid count");
    }

    [Fact]
    public void GetPurchasesByPeriod_InvalidPeriod_ReturnsError()
    {
        // Arrange
        var tools = BuildToolsWithReceipts();

        // Act
        var result = tools.GetPurchasesByPeriod(1, "quarter");

        // Assert
        result.Should().Contain("Invalid period");
    }

    [Fact]
    public void GetPurchasesByPeriod_EmptyDatabase_ReturnsNoReceipts()
    {
        // Arrange
        var tools = BuildToolsWithReceipts();

        // Act
        var result = tools.GetPurchasesByPeriod(1, "day");

        // Assert
        result.Should().Contain("No receipts found");
    }

    /// <summary>
    /// Finds the most recent Monday on or before the given date.
    /// </summary>
    private static DateOnly MostRecentMonday(DateOnly date)
    {
        var diff = (date.DayOfWeek - DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }
}
