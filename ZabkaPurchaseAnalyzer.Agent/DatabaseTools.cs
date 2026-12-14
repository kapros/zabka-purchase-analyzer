using System.ComponentModel;
using ZabkaPurchaseAnalyzer.Core;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Function tools that allow the agent to read purchase data from the local database.
/// Each method is exposed to the agent as an <see cref="Microsoft.Extensions.AI.AIFunction"/>
/// via <see cref="Microsoft.Extensions.AI.AIFunctionFactory.Create{T}"/>.
/// </summary>
public sealed class DatabaseTools
{
    private readonly IReceiptRepository _receiptRepository;

    /// <summary>
    /// Initializes a new instance of the <see cref="DatabaseTools"/> class.
    /// </summary>
    /// <param name="receiptRepository">The receipt repository used to query the database.</param>
    public DatabaseTools(IReceiptRepository receiptRepository)
    {
        ArgumentNullException.ThrowIfNull(receiptRepository);
        _receiptRepository = receiptRepository;
    }

    /// <summary>
    /// Returns the total amount spent across all receipts in the database, formatted as PLN.
    /// </summary>
    /// <returns>A human-readable summary of the total spend.</returns>
    [Description("Get the total amount spent across all receipts in the database.")]
    public string GetTotalSpend()
    {
        var result = _receiptRepository.GetAll();
        if (!result.IsOk)
        {
            return $"Unable to read receipts from the database: {result.Error!.Message}";
        }

        var receipts = result.Ok!;
        if (receipts.Count == 0)
        {
            return "No receipts have been recorded in the database yet.";
        }

        var totalGrosz = receipts.Sum(r => r.TotalGrosz);
        return $"Total spend across {receipts.Count} receipt(s): {FormatPln(totalGrosz)}.";
    }

    /// <summary>
    /// Returns the most recent receipts in the database.
    /// </summary>
    /// <param name="count">The maximum number of recent receipts to return (default: 5).</param>
    /// <returns>A human-readable list of recent receipts.</returns>
    [Description("Get the most recent receipts from the database.")]
    public string GetRecentReceipts(int count = 5)
    {
        var result = _receiptRepository.GetAll();
        if (!result.IsOk)
        {
            return $"Unable to read receipts from the database: {result.Error!.Message}";
        }

        var receipts = result.Ok!;
        if (receipts.Count == 0)
        {
            return "No receipts have been recorded in the database yet.";
        }

        var recent = receipts
            .OrderByDescending(r => r.SaleTimestamp)
            .Take(count > 0 ? count : 5);

        var lines = recent.Select(r =>
            $"- {r.SaleTimestamp:yyyy-MM-dd} | {FormatPln(r.TotalGrosz)} | {r.LineItems.Count} item(s)");

        return $"Recent receipts (most recent first):\n{string.Join("\n", lines)}";
    }

    /// <summary>
    /// Returns receipts within a date range.
    /// </summary>
    /// <param name="from">Start date (inclusive) in yyyy-MM-dd format.</param>
    /// <param name="to">End date (inclusive) in yyyy-MM-dd format.</param>
    /// <returns>A human-readable summary of receipts in the date range.</returns>
    [Description("Get receipts within a date range, from and to are yyyy-MM-dd dates.")]
    public string GetReceiptsByDateRange(string from, string to)
    {
        if (!DateTime.TryParse(from, out var fromDate) || !DateTime.TryParse(to, out var toDate))
        {
            return "Invalid date format. Please use yyyy-MM-dd for both dates.";
        }

        var result = _receiptRepository.GetByDateRange(
            new DateTimeOffset(fromDate),
            new DateTimeOffset(toDate).AddDays(1).AddTicks(-1));

        if (!result.IsOk)
        {
            return $"Unable to read receipts from the database: {result.Error!.Message}";
        }

        var receipts = result.Ok!;
        if (receipts.Count == 0)
        {
            return $"No receipts found between {from} and {to}.";
        }

        var totalGrosz = receipts.Sum(r => r.TotalGrosz);
        return $"Found {receipts.Count} receipt(s) between {from} and {to}, totaling {FormatPln(totalGrosz)}.";
    }

    private static string FormatPln(int grosz) =>
        (grosz / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}
