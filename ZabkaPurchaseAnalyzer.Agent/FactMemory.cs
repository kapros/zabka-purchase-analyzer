using System.Text;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Default implementation of <see cref="IFactMemory"/> that formats known facts
/// as a text block for inclusion in agent system instructions.
/// </summary>
public sealed class FactMemory : IFactMemory
{
    private readonly IFactMemoryStore _store;
    private readonly MemoryOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="FactMemory"/> class.
    /// </summary>
    /// <param name="store">The underlying fact memory store.</param>
    /// <param name="options">The memory options.</param>
    public FactMemory(IFactMemoryStore store, MemoryOptions options)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(options);

        _store = store;
        _options = options;
    }

    /// <inheritdoc/>
    public bool Enabled => _options.Enabled;

    /// <inheritdoc/>
    public async Task<string> GetFactsBlockAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (!Enabled || string.IsNullOrEmpty(sessionId))
        {
            return string.Empty;
        }

        var facts = await _store.GetFactsAsync(sessionId, _options.MaxFacts, cancellationToken);
        if (facts.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("## Known facts");
        sb.AppendLine("The following facts have been learned about the user during this session. Reference them when relevant.");
        sb.AppendLine();

        foreach (var fact in facts)
        {
            sb.AppendLine($"- {fact.FactKey}: {fact.FactValue} (confidence: {fact.Confidence:P0})");
        }

        return sb.ToString();
    }

    /// <inheritdoc/>
    public Task RecordFactAsync(string sessionId, string factKey, string factValue, double confidence, int sourceTurn, CancellationToken cancellationToken = default)
        => _store.UpsertFactAsync(sessionId, new FactEntry(factKey, factValue, confidence, sourceTurn, DateTimeOffset.UtcNow), cancellationToken);

    /// <inheritdoc/>
    public Task RemoveFactAsync(string sessionId, string factKey, CancellationToken cancellationToken = default)
        => _store.RemoveFactAsync(sessionId, factKey, cancellationToken);

    /// <inheritdoc/>
    public Task ClearAsync(string sessionId, CancellationToken cancellationToken = default)
        => _store.ClearAsync(sessionId, cancellationToken);
}