using System.Text;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Default implementation of <see cref="IMemory"/> that formats conversation history
/// as a text block for inclusion in agent system instructions.
/// </summary>
public sealed class ConversationMemory : IMemory
{
    private readonly IMemoryStore _store;
    private readonly MemoryOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConversationMemory"/> class.
    /// </summary>
    /// <param name="store">The underlying memory store.</param>
    /// <param name="options">The memory options.</param>
    public ConversationMemory(IMemoryStore store, MemoryOptions options)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(options);

        _store = store;
        _options = options;
    }

    /// <inheritdoc/>
    public bool Enabled => _options.Enabled;

    /// <inheritdoc/>
    public async Task<string> GetHistoryBlockAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (!Enabled || string.IsNullOrEmpty(sessionId))
        {
            return string.Empty;
        }

        var history = await _store.GetHistoryAsync(sessionId, _options.MaxTurns, cancellationToken);
        if (history.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("## Recent conversation history");
        sb.AppendLine("The following are earlier turns in this conversation. Reference them when the user asks follow-up questions.");
        sb.AppendLine();

        foreach (var entry in history)
        {
            var roleLabel = entry.Role switch
            {
                "user" => "User",
                "assistant" => "Assistant",
                "tool" => "Tool",
                _ => entry.Role
            };
            sb.AppendLine($"{roleLabel}: {entry.Content}");
        }

        return sb.ToString();
    }

    /// <inheritdoc/>
    public Task RecordUserTurnAsync(string sessionId, string content, CancellationToken cancellationToken = default)
        => _store.AppendAsync(sessionId, new MemoryEntry("user", content, DateTimeOffset.UtcNow), cancellationToken);

    /// <inheritdoc/>
    public Task RecordAssistantTurnAsync(string sessionId, string content, CancellationToken cancellationToken = default)
        => _store.AppendAsync(sessionId, new MemoryEntry("assistant", content, DateTimeOffset.UtcNow), cancellationToken);

    /// <inheritdoc/>
    public Task ClearAsync(string sessionId, CancellationToken cancellationToken = default)
        => _store.ClearAsync(sessionId, cancellationToken);
}