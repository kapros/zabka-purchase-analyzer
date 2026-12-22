namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// A single conversation turn stored in agent memory.
/// </summary>
/// <param name="Role">The role of the message author: <c>user</c>, <c>assistant</c>, or <c>tool</c>.</param>
/// <param name="Content">The message content.</param>
/// <param name="Timestamp">When the turn occurred (UTC).</param>
public readonly record struct MemoryEntry(string Role, string Content, DateTimeOffset Timestamp);