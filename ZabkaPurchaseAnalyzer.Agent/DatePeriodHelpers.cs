using System;
using System.Globalization;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Enum representing a time period unit for date range computations.
/// </summary>
public enum PeriodUnit
{
    /// <summary>Day or days</summary>
    Day,
    /// <summary>Week or weeks</summary>
    Week,
    /// <summary>Month or months</summary>
    Month
}

/// <summary>
/// Shared period-and-date computation used by multiple agent tools.
/// Centralises the logic so future changes (e.g. adding "quarter"/"year")
/// touch exactly one place.
/// </summary>
public static class DatePeriodHelpers
{
    /// <summary>
    /// Most-recent Monday on or before the given date (algorithm already in DatabaseTools).
    /// </summary>
    public static DateOnly MostRecentMonday(DateOnly date)
    {
        var diff = (date.DayOfWeek - DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    /// <summary>
    /// Convert a count and PeriodUnit into a date range [from, to] anchored to the most recent Monday.
    /// </summary>
    /// <remarks>
    /// - Days: from = anchorDate - (count - 1) days, to = end of that day.
    /// - Weeks: from = most-recent Monday - (count - 1) * 7 days, to = end of the
    ///   Monday-anchored week.
    /// - Months: from = anchorDate - (count - 1) months (day preserved), to = end of
    ///   that month.
    /// </remarks>
    public static (DateOnly from, DateOnly to) GetPeriodRange(
        int count,
        PeriodUnit? unit,
        DateOnly? anchorDate = null
    )
    {
        var today = anchorDate ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToLocalTime().DateTime);

        DateOnly from;
        DateOnly to;

        switch (unit)
        {
            case PeriodUnit.Day:
                from = today.AddDays(-(count - 1));
                to = from;
                break;

            case PeriodUnit.Week:
                var monday = MostRecentMonday(today);
                from = monday.AddDays(-(count - 1) * 7);
                to = from.AddDays(6);
                break;

            case PeriodUnit.Month:
                from = today.AddMonths(-(count - 1));
                var endOfMonth = new DateTime(from.Year, from.Month, 1).AddMonths(1).AddDays(-1);
                to = DateOnly.FromDateTime(endOfMonth);
                break;

            default:
                from = today.AddDays(-(count - 1));
                to = from;
                break;
        }

        return (from, to);
    }

    /// <summary>
    /// Returns the period string in correct singular/plural form.
    /// </summary>
    public static string FormatUnit(PeriodUnit? unit, int count) => unit switch
    {
        PeriodUnit.Day => count == 1 ? "day" : "days",
        PeriodUnit.Week => count == 1 ? "week" : "weeks",
        PeriodUnit.Month => count == 1 ? "month" : "months",
        _ => unit?.ToString().ToLowerInvariant() ?? "unknown"
    };

    /// <summary>
    /// Resolves a period string ("day"/"days", "week"/"weeks", "month"/"months") into a <see cref="PeriodUnit"/>. Returns <c>null</c> for unrecognised values.
    /// </summary>
    public static PeriodUnit? ResolvePeriodUnit(string? period)
    {
        if (string.IsNullOrWhiteSpace(period)) return null;
        var p = period.Trim().ToLowerInvariant();
        return p switch
        {
            "day" or "days" => PeriodUnit.Day,
            "week" or "weeks" => PeriodUnit.Week,
            "month" or "months" => PeriodUnit.Month,
            _ => null
        };
    }

    /// <summary>
    /// Gets the start of the Warsaw day for a given DateOnly.
    /// </summary>
    public static DateOnly StartOfWarsawDay(DateOnly date)
    {
        var dateTime = DateTime.SpecifyKind(new DateTime(date.Year, date.Month, date.Day), DateTimeKind.Unspecified);
        var warsawTime = TimeZoneInfo.ConvertTime(dateTime, TimeZoneInfo.Utc, TimeZoneInfo.FindSystemTimeZoneById("F. Europe Warsaw"));
        return DateOnly.FromDateTime(warsawTime);
    }

    /// <summary>
    /// Gets the end of the Warsaw day for a given DateOnly.
    /// </summary>
    public static DateOnly EndOfWarsawDay(DateOnly date)
    {
        var dateTime = DateTime.SpecifyKind(new DateTime(date.Year, date.Month, date.Day), DateTimeKind.Unspecified);
        var warsawTime = TimeZoneInfo.ConvertTime(dateTime, TimeZoneInfo.Utc, TimeZoneInfo.FindSystemTimeZoneById("F. Europe Warsaw"));
        return DateOnly.FromDateTime(warsawTime.AddDays(1).AddTicks(-1));
    }}
