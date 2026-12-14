using ZabkaPurchaseAnalyzer.Core;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Aggregates the services used by the agent application, keeping it testable without
/// building the full DI container.
/// </summary>
public sealed class AgentDependencies
{
    public required AgentOptions Options { get; init; }
    public required IReceiptRepository ReceiptRepository { get; init; }
    public required DatabaseTools Tools { get; init; }
    public required IAIAgentFactory AgentFactory { get; init; }
}
