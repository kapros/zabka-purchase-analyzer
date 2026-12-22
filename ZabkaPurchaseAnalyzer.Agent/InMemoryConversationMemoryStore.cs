using System.Collections.Concurrent;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// In-memory only implementation of <see cref="IMemoryStore"/>. History is lost when the
/// process exits. Useful for tests and demos.
/// </summary>
public sealed class InMemoryConversationMemoryStore : IMemoryStore
{
    private readonly ConcurrentDictionary<string, List<MemoryEntry>> _sessions = new();

    /// <inheritdoc/>
    public Task<IReadOnlyList<MemoryEntry>> GetHistoryAsync(string sessionId, int maxTurns, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_sessions.TryGetValue(sessionId, out var entries))
        {
            var recent = entries
                .Skip(Math.Max(0, entries.Count - maxTurns))
                .ToList();
            return Task.FromResult<IReadOnlyList<MemoryEntry>>(recent);
        }

        return Task.FromResult<IReadOnlyList<MemoryEntry>>(new List<MemoryEntry>());
    }

    /// <inheritdoc/>
    public Task AppendAsync(string sessionId, MemoryEntry entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _sessions.AddOrUpdate(
            sessionId,
            _ => new List<MemoryEntry> { entry },
            (_, list) =>
            {
                list.Add(entry);
                return list;
            });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task ClearAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _sessions.TryRemove(sessionId, out _);
        return Task.CompletedTask;
    }
}