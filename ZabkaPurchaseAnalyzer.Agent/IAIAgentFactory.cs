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
    /// <returns>A configured <see cref="AIAgent"/>.</returns>
    AIAgent CreateAgent();
}
