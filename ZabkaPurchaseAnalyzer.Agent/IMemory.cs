namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Higher-level memory service that formats conversation history for injection into
/// agent system instructions.
/// </summary>
public interface IMemory
{
    /// <summary>
    /// Whether memory is enabled.
    /// </summary>
    bool Enabled { get; }

    /// <summary>
    /// Returns a formatted text block of recent conversation history for <paramref name="sessionId"/>,
    /// suitable for inclusion in system instructions. Returns an empty string when disabled or empty.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<string> GetHistoryBlockAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a user turn for <paramref name="sessionId"/>.
    /// </summary>
    Task RecordUserTurnAsync(string sessionId, string content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an assistant turn for <paramref name="sessionId"/>.
    /// </summary>
    Task RecordAssistantTurnAsync(string sessionId, string content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears all memory for <paramref name="sessionId"/>.
    /// </summary>
    Task ClearAsync(string sessionId, CancellationToken cancellationToken = default);
}