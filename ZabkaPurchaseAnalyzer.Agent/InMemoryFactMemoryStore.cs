using System.Collections.Concurrent;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// In-memory only implementation of <see cref="IFactMemoryStore"/>. Facts are lost when
/// the process exits. Useful for tests and demos.
/// </summary>
public sealed class InMemoryFactMemoryStore : IFactMemoryStore
{
    private readonly ConcurrentDictionary<string, Dictionary<string, FactEntry>> _sessions = new();

    /// <inheritdoc/>
    public Task<IReadOnlyList<FactEntry>> GetFactsAsync(string sessionId, int maxFacts, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_sessions.TryGetValue(sessionId, out var facts))
        {
            var result = facts
                .Values
                .OrderByDescending(f => f.UpdatedAt)
                .Take(maxFacts)
                .ToList();
            return Task.FromResult<IReadOnlyList<FactEntry>>(result);
        }

        return Task.FromResult<IReadOnlyList<FactEntry>>(new List<FactEntry>());
    }

    /// <inheritdoc/>
    public Task UpsertFactAsync(string sessionId, FactEntry entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _sessions.AddOrUpdate(
            sessionId,
            _ => new Dictionary<string, FactEntry> { [entry.FactKey] = entry },
            (_, dict) =>
            {
                dict[entry.FactKey] = entry;
                return dict;
            });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task RemoveFactAsync(string sessionId, string factKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_sessions.TryGetValue(sessionId, out var facts))
        {
            facts.Remove(factKey);
        }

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