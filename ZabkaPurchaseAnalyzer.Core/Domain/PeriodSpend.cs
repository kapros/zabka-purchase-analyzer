namespace ZabkaPurchaseAnalyzer.Core.Domain;

/// <summary>
/// Represents spending aggregated over a period (month or week).
/// </summary>
/// <param name="Year">The year of the period.</param>
/// <param name="PeriodNumber">The period number (month 1-12 or week 1-53).</param>
/// <param name="TotalGrosz">The total spending in grosz.</param>
/// <param name="TransactionCount">The number of transactions in the period.</param>
public record PeriodSpend(
    int Year,
    int PeriodNumber,
    int TotalGrosz,
    int TransactionCount
);