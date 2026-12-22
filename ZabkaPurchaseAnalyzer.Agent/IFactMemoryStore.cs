using System.Collections.Generic;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Abstraction for persisting and retrieving structured facts for agent memory.
/// Implementations choose where facts are stored (in-memory, SQLite, etc.).
/// </summary>
public interface IFactMemoryStore
{
    /// <summary>
    /// Returns facts for <paramref name="sessionId"/>, ordered by <c>UpdatedAt</c> descending,
    /// capped at <paramref name="maxFacts"/>.
    /// </summary>
    Task<IReadOnlyList<FactEntry>> GetFactsAsync(string sessionId, int maxFacts, CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts a fact for <paramref name="sessionId"/> keyed by <paramref name="entry.FactKey"/>.
    /// Last-write-wins on conflict.
    /// </summary>
    Task UpsertFactAsync(string sessionId, FactEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a fact by key for <paramref name="sessionId"/>.
    /// </summary>
    Task RemoveFactAsync(string sessionId, string factKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes all facts for <paramref name="sessionId"/>.
    /// </summary>
    Task ClearAsync(string sessionId, CancellationToken cancellationToken = default);
}