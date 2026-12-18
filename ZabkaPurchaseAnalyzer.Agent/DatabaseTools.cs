using System.ComponentModel;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Function tools that allow the agent to query purchase data and analytics from the local database.
/// Delegates all period computation, querying, and formatting to <see cref="IPurchaseQueryService"/>.
/// </summary>
public sealed class DatabaseTools
{
    private const int DefaultProductLimit = 10;

    private readonly IPurchaseQueryService _queryService;

    /// <summary>
    /// Initializes a new instance of the <see cref="DatabaseTools"/> class.
    /// </summary>
    /// <param name="queryService">The purchase query service backing all tool calls.</param>
    public DatabaseTools(IPurchaseQueryService queryService)
    {
        ArgumentNullException.ThrowIfNull(queryService);
        _queryService = queryService;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DatabaseTools"/> class from underlying repositories/analytics.
    /// </summary>
    public DatabaseTools(
        IReceiptRepository receiptRepository,
        ISpendAnalytics spendAnalytics,
        IProductFrequency productFrequency,
        Func<DateOnly>? todayProvider = null)
        : this(new PurchaseQueryService(receiptRepository, spendAnalytics, productFrequency, todayProvider))
    {
    }

    /// <summary>
    /// Returns receipts within the date range computed from <paramref name="period"/> and <paramref name="count"/>.
    /// </summary>
    [Description("Get receipts for a period. period is mandatory (day, days, week, weeks, month, months, or year). Singular (day, week, month, year) returns only that period (count=0 for current, 1 for 1 period ago, 2 for 2 periods ago). Plural (days, weeks, months) returns from count periods ago through today. Weeks and months plural start on Monday; day/days use exact days.")]
    public string GetReceiptsByDateRange(
        [Description("Mandatory period unit: day, days, week, weeks, month, months, or year.")] string period,
        [Description("Number of periods back: 0 for current period (today, this week, this month, this year), 1 for 1 period ago (yesterday, last week, last month, last year), 2 for 2 ago, etc. Must be >= 1 for plural periods (days, weeks, months).")] int count = 0)
        => _queryService.GetReceiptsByDateRange(period, count);

    /// <summary>
    /// Returns total spend within the date range computed from <paramref name="period"/> and <paramref name="count"/>.
    /// </summary>
    [Description("Get total spend for a period using spend analytics. period is mandatory (day, days, week, weeks, month, months, or year). Singular (day, week, month, year) returns only that period (count=0 for current, 1 for 1 period ago, 2 for 2 periods ago). Plural (days, weeks, months) returns from count periods ago through today. Weeks and months plural start on Monday; day/days use exact days.")]
    public string GetTotalSpendByDateRange(
        [Description("Mandatory period unit: day, days, week, weeks, month, months, or year.")] string period,
        [Description("Number of periods back: 0 for current period (today, this week, this month, this year), 1 for 1 period ago (yesterday, last week, last month, last year), 2 for 2 ago, etc. Must be >= 1 for plural periods (days, weeks, months).")] int count = 0)
        => _queryService.GetTotalSpendByDateRange(period, count);

    /// <summary>
    /// Returns the most frequently purchased products within the date range computed from <paramref name="period"/> and <paramref name="count"/>.
    /// </summary>
    [Description("Get the most frequently purchased products for a period. period is mandatory (day, days, week, weeks, month, months, or year). Singular (day, week, month, year) returns only that period (count=0 for current, 1 for 1 period ago, 2 for 2 periods ago). Plural (days, weeks, months) returns from count periods ago through today. Weeks and months plural start on Monday; day/days use exact days.")]
    public string GetMostPurchasedByDateRange(
        [Description("Mandatory period unit: day, days, week, weeks, month, months, or year.")] string period,
        [Description("Number of periods back: 0 for current period (today, this week, this month, this year), 1 for 1 period ago (yesterday, last week, last month, last year), 2 for 2 ago, etc. Must be >= 1 for plural periods (days, weeks, months).")] int count = 0,
        [Description("Maximum number of products to return (default: 10).")] int limit = DefaultProductLimit)
        => _queryService.GetMostPurchasedByDateRange(period, count, limit);
}
