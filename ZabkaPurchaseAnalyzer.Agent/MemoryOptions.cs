namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Settings for agent conversation history memory, bound from the <c>Agent:Memory</c>
/// section of <c>appsettings.json</c> (overridable via <c>ZABKA_AGENT__MEMORY__*</c>
/// environment variables).
/// </summary>
public sealed class MemoryOptions
{
    /// <summary>
    /// Gets or sets whether conversation history memory is active.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum number of recent turns to keep in memory and inject
    /// into the agent context.
    /// </summary>
    public int MaxTurns { get; set; } = 20;

    /// <summary>
    /// Gets or sets the maximum number of facts to keep per session (Option B).
    /// </summary>
    public int MaxFacts { get; set; } = 100;

    /// <summary>
    /// Gets or sets the store type selector. <c>ConversationHistory</c> uses this option.
    /// </summary>
    public string StoreType { get; set; } = "ConversationHistory";

    /// <summary>
    /// Gets or sets the SQLite table name used for persistence.
    /// </summary>
    public string DiskTable { get; set; } = "agent_conversation_history";

    /// <summary>
    /// Gets or sets an optional disk path for a file-based store fallback (reserved for future use).
    /// </summary>
    public string? DiskPath { get; set; }
}