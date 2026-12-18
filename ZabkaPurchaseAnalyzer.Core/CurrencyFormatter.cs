using System.Globalization;

namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// Shared formatting helpers for monetary and quantity values.
/// </summary>
public static class CurrencyFormatter
{
    /// <summary>
    /// Formats an integer amount in grosz as a PLN decimal string with two fractional digits.
    /// </summary>
    public static string FormatPln(int grosz) =>
        (grosz / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}
