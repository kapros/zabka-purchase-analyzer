using Microsoft.Agents.AI;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Creates a configured <see cref="AIAgent"/> backed by a pluggable chat client.
/// </summary>
public interface IAIAgentFactory
{
    /// <summary>
    /// Creates an agent instance configured with the database-reading tools.
    /// </summary>
    /// <param name="userQuery">Optional user query used for progressive skill disclosure.
    /// When provided, only skills whose <see cref="ISkill.IsApplicable"/> returns true
    /// for this query are incorporated into the agent's system instructions.</param>
    /// <param name="sessionId">Optional session identifier for conversation memory scoping.</param>
    /// <returns>A configured <see cref="AIAgent"/>.</returns>
    AIAgent CreateAgent(string? userQuery = null, string? sessionId = null);
}
