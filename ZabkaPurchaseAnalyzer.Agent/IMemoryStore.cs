using System.Collections.Generic;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Abstraction for persisting and retrieving conversation history for agent memory.
/// Implementations choose where history is stored (in-memory, SQLite, etc.).
/// </summary>
public interface IMemoryStore
{
    /// <summary>
    /// Returns the most recent <paramref name="maxTurns"/> entries for <paramref name="sessionId"/>,
    /// ordered oldest-to-newest.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="maxTurns">Maximum number of recent turns to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<MemoryEntry>> GetHistoryAsync(string sessionId, int maxTurns, CancellationToken cancellationToken = default);

    /// <summary>
    /// Appends a single turn to the session's history.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="entry">The conversation turn to append.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task AppendAsync(string sessionId, MemoryEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes all history for <paramref name="sessionId"/>.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task ClearAsync(string sessionId, CancellationToken cancellationToken = default);
}