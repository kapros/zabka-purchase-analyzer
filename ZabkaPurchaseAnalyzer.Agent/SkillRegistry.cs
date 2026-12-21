using System.Collections.Generic;
using System.Linq;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Registry that holds all agent skills and composes guidance content progressively,
/// only including skills whose <see cref="ISkill.IsApplicable"/> returns true for the
/// current user query.
/// </summary>
public sealed class SkillRegistry
{
    private readonly IEnumerable<ISkill> _skills;

    /// <summary>
    /// Creates a new <see cref="SkillRegistry"/>.
    /// </summary>
    /// <param name="skills">The skills available to the agent.</param>
    public SkillRegistry(IEnumerable<ISkill> skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        _skills = skills.ToList();
    }

    /// <summary>
    /// Returns the combined guidance content from all skills applicable to the given query,
    /// ordered by descending priority. Returns an empty string when no skills apply.
    /// </summary>
    /// <param name="userQuery">The user's natural-language query, or <c>null</c>.</param>
    public string GetApplicableGuidance(string? userQuery)
    {
        var applicable = _skills
            .Where(s => s.IsApplicable(userQuery))
            .OrderByDescending(s => s.Priority)
            .ToList();

        if (applicable.Count == 0)
        {
            return string.Empty;
        }

        return string.Join("\n\n---\n\n",
            applicable.Select(s => $"## {s.Name}\n{s.GetContent()}"));
    }

    /// <summary>
    /// Returns the names of all registered skills (useful for logging/diagnostics).
    /// </summary>
    public IReadOnlyList<string> SkillNames =>
        _skills.Select(s => s.Name).ToList();
}