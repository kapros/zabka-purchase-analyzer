namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Higher-level fact memory service that formats known facts for injection into
/// agent system instructions.
/// </summary>
public interface IFactMemory
{
    /// <summary>
    /// Whether fact memory is enabled.
    /// </summary>
    bool Enabled { get; }

    /// <summary>
    /// Returns a formatted text block of known facts for <paramref name="sessionId"/>,
    /// suitable for inclusion in system instructions. Returns an empty string when disabled or empty.
    /// </summary>
    Task<string> GetFactsBlockAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records or updates a fact for <paramref name="sessionId"/>.
    /// </summary>
    Task RecordFactAsync(string sessionId, string factKey, string factValue, double confidence, int sourceTurn, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a fact by key for <paramref name="sessionId"/>.
    /// </summary>
    Task RemoveFactAsync(string sessionId, string factKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears all facts for <paramref name="sessionId"/>.
    /// </summary>
    Task ClearAsync(string sessionId, CancellationToken cancellationToken = default);
}