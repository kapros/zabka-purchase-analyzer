using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Domain;

namespace ZabkaPurchaseAnalyzer.Core.Analytics;

/// <summary>
/// Coordinates period resolution and analytics/repository queries for date-range summaries.
/// </summary>
public sealed class PurchaseQueryService : IPurchaseQueryService
{
    private readonly IReceiptRepository _receiptRepository;
    private readonly ISpendAnalytics _spendAnalytics;
    private readonly IProductFrequency _productFrequency;
    private readonly Func<DateOnly>? _todayProvider;
    private readonly string _connectionString;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseQueryService"/> class.
    /// </summary>
    public PurchaseQueryService(
        string connectionString,
        IReceiptRepository receiptRepository,
        ISpendAnalytics spendAnalytics,
        IProductFrequency productFrequency,
        Func<DateOnly>? todayProvider = null)
    {
        ArgumentNullException.ThrowIfNull(receiptRepository);
        ArgumentNullException.ThrowIfNull(spendAnalytics);
        ArgumentNullException.ThrowIfNull(productFrequency);

        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _receiptRepository = receiptRepository;
        _spendAnalytics = spendAnalytics;
        _productFrequency = productFrequency;
        _todayProvider = todayProvider;
    }

    /// <inheritdoc/>
    public string GetReceiptsByDateRange(string period, int count = 0)
    {
        if (!DatePeriodHelpers.TryResolveDateRange(period, count, out var range, out var error, _todayProvider))
        {
            return error;
        }

        var result = _receiptRepository.GetByDateRange(range.FromTimestamp, range.ToTimestamp);
        if (!result.IsOk)
        {
            return $"Unable to read receipts from the database: {result.Error!.Message}";
        }

        var receipts = result.Ok!;
        if (receipts.Count == 0)
        {
            return $"No receipts found for {range.FromDate:yyyy-MM-dd} to {range.ToDate:yyyy-MM-dd}.";
        }

        var totalGrosz = receipts.Sum(r => r.TotalGrosz);
        var lines = receipts
            .OrderByDescending(r => r.SaleTimestamp)
            .Select(FormatReceiptLine);

        return $"Receipts for {range.FromDate:yyyy-MM-dd} to {range.ToDate:yyyy-MM-dd}: {receipts.Count} receipt(s), totaling {CurrencyFormatter.FormatPln(totalGrosz)} PLN.\n{string.Join("\n", lines)}";
    }

    /// <inheritdoc/>
    public string GetTotalSpendByDateRange(string period, int count = 0)
    {
        if (!DatePeriodHelpers.TryResolveDateRange(period, count, out var range, out var error, _todayProvider))
        {
            return error;
        }

        var useWeekly = range.Unit == PeriodUnit.Week;
        var result = useWeekly
            ? _spendAnalytics.GetWeeklySpend(range.FromTimestamp, range.ToTimestamp)
            : _spendAnalytics.GetMonthlySpend(range.FromTimestamp, range.ToTimestamp);

        if (!result.IsOk)
        {
            return $"Unable to compute spend analytics: {result.Error!.Message}";
        }

        var periods = result.Ok!;
        if (periods.Count == 0)
        {
            return $"No spend recorded for {range.FromDate:yyyy-MM-dd} to {range.ToDate:yyyy-MM-dd}.";
        }

        var totalGrosz = periods.Sum(p => p.TotalGrosz);
        var totalTransactions = periods.Sum(p => p.TransactionCount);
        var header = $"Total spend for {range.FromDate:yyyy-MM-dd} to {range.ToDate:yyyy-MM-dd}: {CurrencyFormatter.FormatPln(totalGrosz)} PLN across {totalTransactions} receipt(s).";

        if (periods.Count == 1)
        {
            return header;
        }

        var breakdown = periods.Select(p =>
        {
            var label = useWeekly
                ? $"{p.Year:D4}-W{p.PeriodNumber:D2}"
                : $"{p.Year:D4}-{p.PeriodNumber:D2}";
            return $"- {label}: {CurrencyFormatter.FormatPln(p.TotalGrosz)} PLN ({p.TransactionCount} receipt(s))";
        });

        return $"{header}\n{string.Join("\n", breakdown)}";
    }

    /// <inheritdoc/>
    public string GetMostPurchasedByDateRange(string period, int count = 0, int limit = 10)
    {
        if (limit <= 0)
        {
            return "Invalid limit. Limit must be at least 1.";
        }

        if (!DatePeriodHelpers.TryResolveDateRange(period, count, out var range, out var error, _todayProvider))
        {
            return error;
        }

        var result = _productFrequency.GetTopProducts(limit, range.FromTimestamp, range.ToTimestamp);
        if (!result.IsOk)
        {
            return $"Unable to compute product frequency: {result.Error!.Message}";
        }

        var products = result.Ok!;
        if (products.Count == 0)
        {
            return $"No purchased products found for {range.FromDate:yyyy-MM-dd} to {range.ToDate:yyyy-MM-dd}.";
        }

        var lines = products.Select((p, index) =>
            $"{index + 1}. {p.ProductName}: {p.TotalQuantity.ToString("0.##", CultureInfo.InvariantCulture)}");

        return $"Most purchased products for {range.FromDate:yyyy-MM-dd} to {range.ToDate:yyyy-MM-dd}:\n{string.Join("\n", lines)}";
    }

    private static string FormatReceiptLine(Receipt receipt)
    {
        var baseSummary = $"- {receipt.SaleTimestamp:yyyy-MM-dd} | {CurrencyFormatter.FormatPln(receipt.TotalGrosz)} PLN | {receipt.LineItems.Count} item(s)";
        if (receipt.LineItems.Count == 0)
        {
            return baseSummary;
        }

        var itemsSummary = string.Join(
            ", ",
            receipt.LineItems.Select(i => $"{i.Name} x{i.Quantity.ToString("0.##", CultureInfo.InvariantCulture)}"));
        return $"{baseSummary}: {itemsSummary}";
    }

    /// <inheritdoc/>
    public string ExecuteQuery(string query)
    {
        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = query;

            using var reader = command.ExecuteReader();

            var results = new List<Dictionary<string, object?>>();
            while (reader.Read())
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)!] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                results.Add(row);
            }

            return JsonSerializer.Serialize(results);
        }
        catch (Exception ex)
        {
            return $"Error executing query: {ex.Message}";
        }
    }
}
