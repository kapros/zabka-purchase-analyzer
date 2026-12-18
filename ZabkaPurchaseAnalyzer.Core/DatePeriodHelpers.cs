using ZabkaPurchaseAnalyzer.Core.Archiving;

namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// Time period unit for date range computations.
/// </summary>
public enum PeriodUnit
{
    /// <summary>Day or days</summary>
    Day,
    /// <summary>Week or weeks</summary>
    Week,
    /// <summary>Month or months</summary>
    Month,
    /// <summary>Year</summary>
    Year
}

/// <summary>
/// Parsed period specification indicating unit and singular/plural mode.
/// </summary>
/// <param name="Unit">The period unit.</param>
/// <param name="IsPlural">True for plural ("days", "weeks", "months"), false for singular ("day", "week", "month", "year").</param>
public readonly record struct ResolvedPeriod(PeriodUnit Unit, bool IsPlural);

/// <summary>
/// Resolved inclusive date and timestamp boundaries for a period query.
/// </summary>
public readonly record struct ResolvedDateRange(
    PeriodUnit Unit,
    DateOnly FromDate,
    DateOnly ToDate,
    DateTimeOffset FromTimestamp,
    DateTimeOffset ToTimestamp);

/// <summary>
/// Shared period-and-date computation used by purchase query services and tools.
/// </summary>
public static class DatePeriodHelpers
{
    /// <summary>
    /// Gets today's date in the Europe/Warsaw time zone.
    /// </summary>
    public static DateOnly WarsawToday()
    {
        var warsawNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, WarsawTime.TimeZone);
        return DateOnly.FromDateTime(warsawNow.DateTime);
    }

    /// <summary>
    /// Finds the Monday on or before the given date.
    /// </summary>
    public static DateOnly MostRecentMonday(DateOnly date)
    {
        var diff = (date.DayOfWeek - DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    /// <summary>
    /// Resolves a mandatory period string ("day", "days", "week", "weeks", "month", "months", or "year")
    /// into a <see cref="ResolvedPeriod"/>, or <c>null</c> for unrecognised values.
    /// </summary>
    public static ResolvedPeriod? ResolvePeriod(string? period)
    {
        if (string.IsNullOrWhiteSpace(period))
        {
            return null;
        }

        return period.Trim().ToLowerInvariant() switch
        {
            "day" => new ResolvedPeriod(PeriodUnit.Day, IsPlural: false),
            "days" => new ResolvedPeriod(PeriodUnit.Day, IsPlural: true),
            "week" => new ResolvedPeriod(PeriodUnit.Week, IsPlural: false),
            "weeks" => new ResolvedPeriod(PeriodUnit.Week, IsPlural: true),
            "month" => new ResolvedPeriod(PeriodUnit.Month, IsPlural: false),
            "months" => new ResolvedPeriod(PeriodUnit.Month, IsPlural: true),
            "year" => new ResolvedPeriod(PeriodUnit.Year, IsPlural: false),
            _ => null
        };
    }

    /// <summary>
    /// Validates <paramref name="period"/> and <paramref name="count"/> and resolves the inclusive Warsaw date range.
    /// </summary>
    public static bool TryResolveDateRange(
        string? period,
        int count,
        out ResolvedDateRange range,
        out string error,
        Func<DateOnly>? todayProvider = null)
    {
        var resolved = ResolvePeriod(period);
        if (!resolved.HasValue)
        {
            range = default;
            error = "Invalid period. Must be one of: day, days, week, weeks, month, months, year.";
            return false;
        }

        if (count < 0)
        {
            range = default;
            error = "Invalid count. Count must be 0 or greater.";
            return false;
        }

        if (resolved.Value.IsPlural && count <= 0)
        {
            range = default;
            error = "Invalid count for plural period. Please specify a count of 1 or greater.";
            return false;
        }

        var anchorDate = (todayProvider ?? WarsawToday)();
        var (fromDate, toDate) = GetPeriodRange(
            resolved.Value.Unit,
            resolved.Value.IsPlural,
            count,
            anchorDate);

        range = new ResolvedDateRange(
            resolved.Value.Unit,
            fromDate,
            toDate,
            StartOfWarsawDay(fromDate),
            EndOfWarsawDay(toDate));
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Computes an inclusive <c>[From, To]</c> date range for the given period and offset count.
    /// </summary>
    /// <remarks>
    /// - Singular (<c>day</c>, <c>week</c>, <c>month</c>, <c>year</c>): returns only that single period
    ///   (<paramref name="count"/> = 0 is the current period, 1 is 1 period ago, 2 is 2 periods ago, etc.).
    ///   For <c>week</c>, finds Monday..Sunday of the target week.
    ///   For <c>day</c>, returns the exact day without travelling to Monday.
    /// - Plural (<c>days</c>, <c>weeks</c>, <c>months</c>): returns in a "since" fashion ending at today.
    ///   For <c>weeks</c> and <c>months</c>, the start date travels to the Monday of the target week.
    ///   For <c>days</c>, the start date is <c>today - count</c> days without travelling to Monday.
    /// </remarks>
    public static (DateOnly From, DateOnly To) GetPeriodRange(
        PeriodUnit unit,
        bool isPlural,
        int count,
        DateOnly? anchorDate = null)
    {
        var today = anchorDate ?? WarsawToday();

        if (!isPlural)
        {
            return unit switch
            {
                PeriodUnit.Day => SingleDay(today.AddDays(-count)),
                PeriodUnit.Week => SingleWeek(today.AddDays(-count * 7)),
                PeriodUnit.Month => SingleMonth(today.AddMonths(-count)),
                PeriodUnit.Year => SingleYear(today.AddYears(-count)),
                _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null)
            };
        }

        var from = unit switch
        {
            PeriodUnit.Day => today.AddDays(-count),
            PeriodUnit.Week => MostRecentMonday(today.AddDays(-count * 7)),
            PeriodUnit.Month => MostRecentMonday(today.AddMonths(-count)),
            PeriodUnit.Year => MostRecentMonday(today.AddYears(-count)),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null)
        };

        return (from, today);
    }

    /// <summary>
    /// Gets the inclusive start timestamp (00:00:00.0000000) of the given date in Europe/Warsaw.
    /// </summary>
    public static DateTimeOffset StartOfWarsawDay(DateOnly date)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var offset = WarsawTime.TimeZone.GetUtcOffset(midnight);
        return new DateTimeOffset(midnight, offset);
    }

    /// <summary>
    /// Gets the inclusive end timestamp (23:59:59.9999999) of the given date in Europe/Warsaw.
    /// </summary>
    public static DateTimeOffset EndOfWarsawDay(DateOnly date)
    {
        var endOfDay = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Unspecified);
        var offset = WarsawTime.TimeZone.GetUtcOffset(endOfDay);
        return new DateTimeOffset(endOfDay, offset);
    }

    private static (DateOnly From, DateOnly To) SingleDay(DateOnly date) => (date, date);

    private static (DateOnly From, DateOnly To) SingleWeek(DateOnly dateInWeek)
    {
        var monday = MostRecentMonday(dateInWeek);
        return (monday, monday.AddDays(6));
    }

    private static (DateOnly From, DateOnly To) SingleMonth(DateOnly dateInMonth)
    {
        var first = new DateOnly(dateInMonth.Year, dateInMonth.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return (first, last);
    }

    private static (DateOnly From, DateOnly To) SingleYear(DateOnly dateInYear)
        => (new DateOnly(dateInYear.Year, 1, 1), new DateOnly(dateInYear.Year, 12, 31));
}
