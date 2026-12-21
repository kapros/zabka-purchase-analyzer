namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Contract for agent skills. Skills provide contextual guidance to the agent and are
/// loaded progressively: the harness evaluates <see cref="IsApplicable"/> against the
/// current user query before incorporating the skill's content into system instructions.
/// </summary>
public interface ISkill
{
    /// <summary>
    /// Unique skill name used for logging and ordering.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Human-readable description of what the skill provides.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Returns the guidance text to incorporate into system instructions when the skill is applicable.
    /// </summary>
    string GetContent();

    /// <summary>
    /// Determines whether this skill should be loaded for the given user query.
    /// Return <c>false</c> to keep the skill out of the agent's context (progressive disclosure).
    /// </summary>
    /// <param name="userQuery">The user's natural-language query, or <c>null</c> for interactive startup.</param>
    bool IsApplicable(string? userQuery);

    /// <summary>
    /// Load order: higher values are applied first when composing instructions.
    /// </summary>
    int Priority { get; }
}