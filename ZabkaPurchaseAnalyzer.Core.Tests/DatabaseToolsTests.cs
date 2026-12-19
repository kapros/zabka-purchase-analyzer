using System.Text.Json;
using Microsoft.Extensions.AI;
using ZabkaPurchaseAnalyzer.Agent;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using FluentAssertions;

namespace ZabkaPurchaseAnalyzer.Core.Tests;

public class DatabaseToolsTests
{
    private static readonly DateOnly ThursdayAnchor = new(2026, 12, 17); // Thursday

    private static DateTimeOffset Warsaw(DateOnly date, int hour, int minute)
    {
        var dt = date.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Unspecified);
        var offset = WarsawTime.TimeZone.GetUtcOffset(dt);
        return new DateTimeOffset(dt, offset);
    }

    private static Receipt ReceiptFor(
        int documentNumber,
        DateTimeOffset timestamp,
        int totalGrosz,
        params LineItem[] items)
    {
        return new Receipt(
            DocumentNumber: documentNumber,
            StoreId: "STORE001",
            SaleTimestamp: timestamp,
            TotalGrosz: totalGrosz,
            LineItems: items,
            Discounts: new List<Discount>());
    }

    private static LineItem Item(string name, decimal quantity, int grossTotalGrosz = 100)
        => new(name, quantity, grossTotalGrosz, grossTotalGrosz, "szt", "B");

    private static void DeleteDatabaseFile(string dbPath)
    {
        try
        {
            if (File.Exists(dbPath))
            {
                File.Delete(dbPath);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static (string DbPath, DatabaseTools Tools) BuildToolsWithReceipts(
        DateOnly anchorDate,
        params Receipt[] receipts)
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-tools-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";

        new DbInitializer().Initialize(connectionString).IsOk.Should().BeTrue();

        var repository = new ReceiptRepository(connectionString);
        foreach (var receipt in receipts)
        {
            repository.Insert(receipt).IsOk.Should().BeTrue();
        }

        var spendAnalytics = new SpendAnalytics(connectionString);
        var productFrequency = new ProductFrequency(connectionString);
        var tools = new DatabaseTools(connectionString, repository, spendAnalytics, productFrequency, () => anchorDate);
        return (dbPath, tools);
    }

    // ---- DatePeriodHelpers unit tests -----------------------------------------

    [Theory]
    [InlineData("day", PeriodUnit.Day, false)]
    [InlineData("DAYS", PeriodUnit.Day, true)]
    [InlineData(" week ", PeriodUnit.Week, false)]
    [InlineData("weeks", PeriodUnit.Week, true)]
    [InlineData("month", PeriodUnit.Month, false)]
    [InlineData("months", PeriodUnit.Month, true)]
    [InlineData("year", PeriodUnit.Year, false)]
    public void ResolvePeriod_ValidValues_ReturnsExpected(string input, PeriodUnit expectedUnit, bool expectedPlural)
    {
        var resolved = DatePeriodHelpers.ResolvePeriod(input);
        resolved.Should().NotBeNull();
        resolved!.Value.Unit.Should().Be(expectedUnit);
        resolved.Value.IsPlural.Should().Be(expectedPlural);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("years")]
    [InlineData("quarter")]
    [InlineData("hour")]
    public void ResolvePeriod_InvalidValues_ReturnsNull(string? input)
    {
        DatePeriodHelpers.ResolvePeriod(input).Should().BeNull();
    }

    [Fact]
    public void GetPeriodRange_SingularDay_ReturnsExactDayWithoutMondayRule()
    {
        // Anchor: Thursday 2026-12-17
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Day, isPlural: false, count: 0, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 17)));

        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Day, isPlural: false, count: 1, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 16)));

        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Day, isPlural: false, count: 2, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15)));
    }

    [Fact]
    public void GetPeriodRange_PluralDays_ReturnsSinceCountDaysAgoWithoutMondayRule()
    {
        // Anchor: Thursday 2026-12-17.
        // 5 days ago is Saturday 2026-12-12 (NOT Monday 2026-12-07).
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Day, isPlural: true, count: 5, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 12), new DateOnly(2026, 12, 17)));

        // 10 days ago is Monday 2026-12-07; test with 11 days -> Sunday 2026-12-06 (not Monday).
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Day, isPlural: true, count: 11, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 17)));
    }

    [Fact]
    public void GetPeriodRange_SingularWeek_TwoWeeksAgoFromThursday_ReturnsMondayToSundayOfThatWeek()
    {
        // Today = Thursday 2026-12-17
        // 2 weeks ago = Thursday 2026-12-03 -> Monday 2026-11-30 .. Sunday 2026-12-06
        var range = DatePeriodHelpers.GetPeriodRange(PeriodUnit.Week, isPlural: false, count: 2, ThursdayAnchor);
        range.Should().Be((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6)));
    }

    [Fact]
    public void GetPeriodRange_SingularWeek_CurrentAndLastWeek_ReturnsMondayToSunday()
    {
        // This week (count=0): Mon 2026-12-14 .. Sun 2026-12-20
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Week, isPlural: false, count: 0, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20)));

        // Last week (count=1): Mon 2026-12-07 .. Sun 2026-12-13
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Week, isPlural: false, count: 1, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)));
    }

    [Fact]
    public void GetPeriodRange_PluralWeeks_ReturnsFromMondayOfTargetWeekToToday()
    {
        // Today = Thursday 2026-12-17
        // 2 weeks back = Thursday 2026-12-03 -> Monday 2026-11-30 .. Today 2026-12-17
        var range = DatePeriodHelpers.GetPeriodRange(PeriodUnit.Week, isPlural: true, count: 2, ThursdayAnchor);
        range.Should().Be((new DateOnly(2026, 11, 30), ThursdayAnchor));
    }

    [Fact]
    public void GetPeriodRange_SingularMonth_ReturnsFullCalendarMonthOnly()
    {
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Month, isPlural: false, count: 0, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));

        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Month, isPlural: false, count: 1, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public void GetPeriodRange_PluralMonths_PreservesMondayRuleAndEndsAtToday()
    {
        // Today = Thursday 2026-12-17
        // 2 months ago = Saturday 2026-10-17 -> Monday of that week = 2026-10-12 .. 2026-12-17
        var range = DatePeriodHelpers.GetPeriodRange(PeriodUnit.Month, isPlural: true, count: 2, ThursdayAnchor);
        range.Should().Be((new DateOnly(2026, 10, 12), ThursdayAnchor));
    }

    [Fact]
    public void GetPeriodRange_Year_ReturnsFullCalendarYear()
    {
        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Year, isPlural: false, count: 0, ThursdayAnchor)
            .Should().Be((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));

        DatePeriodHelpers.GetPeriodRange(PeriodUnit.Year, isPlural: false, count: 1, ThursdayAnchor)
            .Should().Be((new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31)));
    }

    // ---- get_receipts_by_date_range ------------------------------------------

    [Fact]
    public void GetReceiptsByDateRange_SingularWeekTwoWeeksAgo_ReturnsOnlyMondayThroughSundayInclusive()
    {
        // Today = Thursday 2026-12-17; 2 weeks ago = Mon 2026-11-30 .. Sun 2026-12-06
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 11, 29), 23, 59), 1100), // Sunday before - excluded
            ReceiptFor(2, Warsaw(new DateOnly(2026, 11, 30), 0, 1), 2200, Item("Chleb", 2m)), // Monday start - included
            ReceiptFor(3, Warsaw(new DateOnly(2026, 12, 6), 23, 59), 3300, Item("Mleko", 1m)), // Sunday end - included
            ReceiptFor(4, Warsaw(new DateOnly(2026, 12, 7), 0, 1), 4400), // Next Monday - excluded
            ReceiptFor(5, Warsaw(ThursdayAnchor, 12, 0), 5500)); // Today - excluded

        try
        {
            var result = tools.GetReceiptsByDateRange("week", 2);

            result.Should().Contain("2026-11-30 to 2026-12-06");
            result.Should().Contain("2 receipt(s), totaling 55.00 PLN");
            result.Should().Contain("22.00 PLN");
            result.Should().Contain("Chleb x2");
            result.Should().Contain("33.00 PLN");
            result.Should().Contain("Mleko x1");
            result.Should().NotContain("11.00");
            result.Should().NotContain("44.00");
            result.Should().NotContain("55.00 PLN |");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    [Fact]
    public void GetReceiptsByDateRange_PluralWeeks_ReturnsSinceTargetMondayThroughToday()
    {
        // Today = Thursday 2026-12-17; weeks count=2 -> 2026-11-30 .. 2026-12-17
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 11, 29), 20, 0), 1100), // excluded
            ReceiptFor(2, Warsaw(new DateOnly(2026, 11, 30), 8, 0), 2000),  // included
            ReceiptFor(3, Warsaw(new DateOnly(2026, 12, 10), 10, 0), 3000), // included
            ReceiptFor(4, Warsaw(ThursdayAnchor, 14, 0), 4000));            // included

        try
        {
            var result = tools.GetReceiptsByDateRange("weeks", 2);

            result.Should().Contain("2026-11-30 to 2026-12-17");
            result.Should().Contain("3 receipt(s), totaling 90.00 PLN");
            result.Should().NotContain("11.00");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    [Fact]
    public void GetReceiptsByDateRange_SingularDayYesterdayAndTwoDaysAgo_ReturnsExactDay()
    {
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 12, 17), 10, 0), 1000), // today
            ReceiptFor(2, Warsaw(new DateOnly(2026, 12, 16), 10, 0), 2000), // yesterday
            ReceiptFor(3, Warsaw(new DateOnly(2026, 12, 15), 10, 0), 3000), // 2 days ago
            ReceiptFor(4, Warsaw(new DateOnly(2026, 12, 14), 10, 0), 4000)); // Monday

        try
        {
            var yesterday = tools.GetReceiptsByDateRange("day", 1);
            yesterday.Should().Contain("2026-12-16 to 2026-12-16");
            yesterday.Should().Contain("1 receipt(s), totaling 20.00 PLN");
            yesterday.Should().NotContain("10.00");
            yesterday.Should().NotContain("30.00");

            var twoDaysAgo = tools.GetReceiptsByDateRange("day", 2);
            twoDaysAgo.Should().Contain("2026-12-15 to 2026-12-15");
            twoDaysAgo.Should().Contain("1 receipt(s), totaling 30.00 PLN");
            twoDaysAgo.Should().NotContain("20.00");
            twoDaysAgo.Should().NotContain("40.00");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    [Fact]
    public void GetReceiptsByDateRange_PluralDaysFive_DoesNotTravelToMonday()
    {
        // Today = Thursday 2026-12-17; 5 days ago = Saturday 2026-12-12 (Monday of that week would be 2026-12-07).
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 12, 7), 10, 0), 9900),  // Monday of prior week - excluded
            ReceiptFor(2, Warsaw(new DateOnly(2026, 12, 11), 10, 0), 8800), // 6 days ago - excluded
            ReceiptFor(3, Warsaw(new DateOnly(2026, 12, 12), 10, 0), 1500), // 5 days ago - included
            ReceiptFor(4, Warsaw(new DateOnly(2026, 12, 17), 10, 0), 2500)); // today - included

        try
        {
            var result = tools.GetReceiptsByDateRange("days", 5);

            result.Should().Contain("2026-12-12 to 2026-12-17");
            result.Should().Contain("2 receipt(s), totaling 40.00 PLN");
            result.Should().NotContain("99.00");
            result.Should().NotContain("88.00");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    // ---- get_total_spend_by_date_range ----------------------------------------

    [Fact]
    public void GetTotalSpendByDateRange_SingularMonth_ReturnsMonthlySpend()
    {
        // Anchor = 2026-12-17; count=1 -> November 2026 (2026-11-01 to 2026-11-30)
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 10, 31), 22, 0), 5000),
            ReceiptFor(2, Warsaw(new DateOnly(2026, 11, 5), 10, 0), 1200),
            ReceiptFor(3, Warsaw(new DateOnly(2026, 11, 25), 18, 0), 2800),
            ReceiptFor(4, Warsaw(new DateOnly(2026, 12, 1), 9, 0), 6000));

        try
        {
            var result = tools.GetTotalSpendByDateRange("month", 1);

            result.Should().Contain("2026-11-01 to 2026-11-30");
            result.Should().Contain("40.00 PLN across 2 receipt(s)");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    [Fact]
    public void GetTotalSpendByDateRange_PluralWeeks_IncludesWeeklyBreakdownAndTotal()
    {
        // Anchor = 2026-12-17; weeks count=1 -> Mon 2026-12-07 .. 2026-12-17 (ISO weeks W50 and W51)
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 12, 6), 12, 0), 9900), // W49 - excluded
            ReceiptFor(2, Warsaw(new DateOnly(2026, 12, 8), 12, 0), 1500), // W50 - included
            ReceiptFor(3, Warsaw(new DateOnly(2026, 12, 15), 12, 0), 2500)); // W51 - included

        try
        {
            var result = tools.GetTotalSpendByDateRange("weeks", 1);

            result.Should().Contain("2026-12-07 to 2026-12-17");
            result.Should().Contain("40.00 PLN across 2 receipt(s)");
            result.Should().Contain("2026-W50: 15.00 PLN");
            result.Should().Contain("2026-W51: 25.00 PLN");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    [Fact]
    public void GetTotalSpendByDateRange_Year_ReturnsFullYearSpend()
    {
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2025, 6, 1), 12, 0), 3000),
            ReceiptFor(2, Warsaw(new DateOnly(2025, 12, 31), 20, 0), 2000),
            ReceiptFor(3, Warsaw(new DateOnly(2026, 1, 1), 12, 0), 9000));

        try
        {
            var result = tools.GetTotalSpendByDateRange("year", 1);

            result.Should().Contain("2025-01-01 to 2025-12-31");
            result.Should().Contain("50.00 PLN across 2 receipt(s)");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    // ---- get_most_purchased_by_date_range -------------------------------------

    [Fact]
    public void GetMostPurchasedByDateRange_FiltersByPeriodAndOrdersByQuantity()
    {
        var (dbPath, tools) = BuildToolsWithReceipts(
            ThursdayAnchor,
            ReceiptFor(1, Warsaw(new DateOnly(2026, 11, 20), 10, 0), 5000, Item("Kawa", 100m)), // outside 10 days
            ReceiptFor(2, Warsaw(new DateOnly(2026, 12, 10), 10, 0), 1000, Item("Chleb", 3m), Item("Mleko", 1m)),
            ReceiptFor(3, Warsaw(new DateOnly(2026, 12, 16), 10, 0), 1500, Item("chleb", 2m), Item("Maslo", 4m)));

        try
        {
            var result = tools.GetMostPurchasedByDateRange("days", 10, limit: 2);

            result.Should().Contain("2026-12-07 to 2026-12-17");
            result.Should().Contain("1. Chleb: 5");
            result.Should().Contain("2. Maslo: 4");
            result.Should().NotContain("Mleko");
            result.Should().NotContain("Kawa");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    // ---- Validation & Tool Schema ---------------------------------------------

    [Fact]
    public void Tools_InvalidInputs_ReturnClearValidationErrors()
    {
        var (dbPath, tools) = BuildToolsWithReceipts(ThursdayAnchor);

        try
        {
            tools.GetReceiptsByDateRange("quarter").Should().Contain("Invalid period");
            tools.GetTotalSpendByDateRange("years").Should().Contain("Invalid period");
            tools.GetReceiptsByDateRange("day", -1).Should().Contain("Invalid count");
            tools.GetReceiptsByDateRange("days", 0).Should().Contain("plural period");
            tools.GetMostPurchasedByDateRange("week", 0, limit: 0).Should().Contain("Invalid limit");
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }

    [Fact]
    public void AIAgentFactory_CreateTools_ExposesExactThreeToolsWithMandatoryPeriod()
    {
        var (dbPath, tools) = BuildToolsWithReceipts(ThursdayAnchor);

        try
        {
            var aiTools = AIAgentFactory.CreateTools(tools);
            var functions = aiTools.OfType<AIFunction>().ToList();

            functions.Select(f => f.Name).Should().BeEquivalentTo(new[]
            {
                "get_receipts_by_date_range",
                "get_total_spend_by_date_range",
                "get_most_purchased_by_date_range",
                "get_database_schema",
                "execute_query"
            });

            foreach (var fn in functions)
            {
                var parameters = new List<string>();
                if (fn.JsonSchema.TryGetProperty("properties", out var props))
                {
                    parameters = props.EnumerateObject()
                        .Select(e => e.Name)
                        .ToList();
                }
                if (parameters.Contains("period"))
                {
                    var required = fn.JsonSchema.GetProperty("required")
                        .EnumerateArray()
                        .Select(e => e.GetString())
                        .ToList();
                    required.Should().Contain("period");
                }
            }
        }
        finally
        {
            DeleteDatabaseFile(dbPath);
        }
    }
}
