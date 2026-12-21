using System.Collections.Generic;
using System.Linq;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Skill that provides guidance to the agent on how to correctly use the three date-range tools:
/// <see cref="DatabaseTools.GetReceiptsByDateRange"/>,
/// <see cref="DatabaseTools.GetTotalSpendByDateRange"/>, and
/// <see cref="DatabaseTools.GetMostPurchasedByDateRange"/>.
///
/// Loaded progressively: only activated when the user query references date-range concepts
/// (receipts, spend, purchased, yesterday, today, week, month, day, etc.).
/// </summary>
public sealed class DateRangeToolGuidanceSkill : ISkill
{
    private static readonly HashSet<string> DateRangeKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "receipt", "spend", "purchased", "product", "yesterday", "today",
        "week", "month", "day", "last", "this", "ago", "period", "date", "time",
        "how much", "how many", "most", "frequent"
    };

    /// <inheritdoc/>
    public string Name => "DateRangeToolGuidance";

    /// <inheritdoc/>
    public string Description =>
        "Guidance on using get_receipts_by_date_range, get_total_spend_by_date_range, " +
        "and get_most_purchased_by_date_range (period/count semantics, singular vs plural).";

    /// <inheritdoc/>
    public int Priority => 100;

    /// <inheritdoc/>
    public bool IsApplicable(string? userQuery)
    {
        if (string.IsNullOrWhiteSpace(userQuery))
        {
            // Not applicable at startup with no query — loaded on first relevant query.
            return false;
        }

        var lower = userQuery.ToLowerInvariant();
        return DateRangeKeywords.Any(kw => lower.Contains(kw));
    }

    /// <inheritdoc/>
    public string GetContent() => """
# Date-Range Tool Guidance

The agent has three date-range tools that share the same period/count semantics:

1. `get_receipts_by_date_range(period, count?)` — returns receipts for a period.
2. `get_total_spend_by_date_range(period, count?)` — returns total spend for a period.
3. `get_most_purchased_by_date_range(period, count?, limit?)` — returns most frequently purchased products for a period.

`period` is mandatory and must be one of: day, days, week, weeks, month, months, year.

Singular forms (day, week, month, year): return only that specific period.
- count=0 = current period (today, this week, this month, this year).
- count=1 = one period ago (yesterday, last week, last month, last year).
- count=2 = two periods ago, etc.
- Singular day fetches that exact day; singular week fetches Monday–Sunday of that week; singular month fetches that calendar month; singular year fetches that calendar year.

Plural forms (days, weeks, months): return from N periods ago through today.
- count must be >= 1 for plural periods.
- days with count N: searches from N days ago through today (no Monday snap).
- weeks with count N: starts from Monday of the week N weeks ago through today.
- months with count N: starts from Monday of the month N months ago through today.

Common mistakes:
- Do not convert "5 days" into "1 week" — use period="days", count=5.
- Do not convert "yesterday" into days — use period="day", count=1.
- Do not use plural period names with count=0 — count must be >= 1 for days/weeks/months.
- Do not convert "two days ago" into days with count=2 — that means "from 2 days ago through today", not just that single day. Use period="day", count=2 for the single day.

Examples:
- "What receipts did I buy last week?" -> period="week", count=1
- "How much did I spend in December?" -> period="month", count=1 (assuming current month is not December)
- "What are the most purchased items this month?" -> period="month", count=0
- "Show me my receipts from the last 5 days" -> period="days", count=5
- "Show me receipts from 2 days ago" -> period="day", count=2
""";
}