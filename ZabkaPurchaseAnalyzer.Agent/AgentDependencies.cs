using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Aggregates the services used by the agent application, keeping it testable without
/// building the full DI container.
/// </summary>
public sealed class AgentDependencies
{
    public required AgentOptions Options { get; init; }
    public required IReceiptRepository ReceiptRepository { get; init; }
    public required ISpendAnalytics SpendAnalytics { get; init; }
    public required IProductFrequency ProductFrequency { get; init; }
    public required IPurchaseQueryService PurchaseQueryService { get; init; }
    public required DatabaseTools Tools { get; init; }
    public required SkillRegistry SkillRegistry { get; init; }
    public required IAIAgentFactory AgentFactory { get; init; }
    public required IMemory Memory { get; init; }
    public required IFactMemory FactMemory { get; init; }
    public required FactExtractionSkill FactExtractionSkill { get; init; }
}
