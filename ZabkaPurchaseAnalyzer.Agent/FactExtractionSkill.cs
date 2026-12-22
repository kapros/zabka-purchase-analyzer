using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Skill that extracts simple structured facts from user queries for fact memory (Option B).
/// Looks for patterns like "I like X", "remember that X", "I am Y", etc.
/// </summary>
public sealed class FactExtractionSkill : ISkill
{
    private static readonly List<(Regex Pattern, string FactKey)> FactPatterns = new()
    {
        (new Regex(@"\bi (?:am|'m)\s+(.+)", RegexOptions.IgnoreCase), "user_attribute"),
        (new Regex(@"\bi like\s+(.+)", RegexOptions.IgnoreCase), "preference"),
        (new Regex(@"\bremember that\s+(.+)", RegexOptions.IgnoreCase), "fact"),
        (new Regex(@"\bmy (?:favorite|preferred)\s+(.+)\s+is\s+(.+)", RegexOptions.IgnoreCase), "preference"),
    };

    /// <inheritdoc/>
    public string Name => "FactExtraction";

    /// <inheritdoc/>
    public string Description =>
        "Extracts simple structured facts (preferences, attributes) from user queries for fact memory.";

    /// <inheritdoc/>
    public int Priority => 50;

    /// <inheritdoc/>
    public bool IsApplicable(string? userQuery)
    {
        if (string.IsNullOrWhiteSpace(userQuery))
        {
            return false;
        }

        var lower = userQuery.ToLowerInvariant();
        return FactPatterns.Any(p => p.Pattern.IsMatch(lower));
    }

    /// <inheritdoc/>
    public string GetContent() => """
# Fact Extraction Guidance

When the user expresses a preference, attribute, or fact about themselves, extract it as a
structured key-value fact and record it using the fact memory service.

Examples:
- "I am vegetarian" -> fact_key="user_attribute", fact_value="vegetarian"
- "I like whole grain bread" -> fact_key="preference", fact_value="whole grain bread"
- "Remember that I have a nut allergy" -> fact_key="fact", fact_value="nut allergy"
- "My favorite store is Warsaw Center" -> fact_key="preference", fact_value="Warsaw Center"

Store facts with an appropriate confidence score (0.0-1.0) based on how explicitly the user stated them.
""";

    /// <summary>
    /// Attempts to extract facts from a user query. Returns zero or more fact key-value pairs.
    /// </summary>
    /// <param name="userQuery">The user's natural-language query.</param>
    /// <returns>Extracted facts, or an empty list if none match.</returns>
    public IReadOnlyList<(string FactKey, string FactValue)> ExtractFacts(string? userQuery)
    {
        var results = new List<(string FactKey, string FactValue)>();

        if (string.IsNullOrWhiteSpace(userQuery))
        {
            return results;
        }

        foreach (var (pattern, factKey) in FactPatterns)
        {
            var match = pattern.Match(userQuery);
            if (match.Success)
            {
                var value = match.Groups[1].Value.Trim();
                if (factKey == "preference" && match.Groups.Count > 2)
                {
                    // "My favorite X is Y" pattern
                    value = match.Groups[2].Value.Trim();
                }
                results.Add((factKey, value));
            }
        }

        return results;
    }
}