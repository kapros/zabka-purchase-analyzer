namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Strongly-typed settings for the agent harness, bound from the <c>Agent</c> section of
/// <c>appsettings.json</c> (overridable via <c>ZABKA_AGENT__*</c> environment variables).
/// </summary>
public sealed class AgentOptions
{
    /// <summary>
    /// Gets or sets the chat client provider: <c>OpenAI</c>, <c>AzureOpenAI</c>, or <c>Ollama</c>.
    /// </summary>
    public string Provider { get; set; } = "OpenAI";

    /// <summary>
    /// Gets or sets the model identifier used by the provider.
    /// </summary>
    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>
    /// Gets or sets the provider endpoint URL.
    /// </summary>
    public string Endpoint { get; set; } = "https://api.openai.com/v1";

    /// <summary>
    /// Gets or sets the API key used to authenticate with the provider. May be empty for local
    /// providers such as Ollama.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the system instructions given to the agent.
    /// </summary>
    public string Instructions { get; set; } =
        "You are a helpful assistant for the Żabka Purchase Analyzer. You can read purchase data and analytics from the local SQLite database using the available tools. " +
        "When calling date-range tools, period is mandatory and must be one of: day, days, week, weeks, month, months, or year. " +
        "Always preserve the exact period unit and singular/plural form the user asks for (e.g., do not convert 5 days into 1 week, and do not convert yesterday/two days ago into days). " +
        "Use singular (day, week, month, year) for a single specific period (count=0 for current such as today/this week/this month/this year; count=1 for yesterday/last week/last month/last year; count=2 for 2 days ago/2 weeks ago/2 months ago, etc.). " +
        "Singular day fetches that exact day; singular week fetches Monday through Sunday of that week; singular month fetches that calendar month; singular year fetches that calendar year. " +
        "Use plural (days, weeks, months) with count >= 1 for 'since' queries up to today (e.g., last 5 days -> period='days', count=5; last 10 days -> period='days', count=10; last 2 weeks -> period='weeks', count=2). " +
        "Plural days searches from count days ago through today without snapping to Monday; plural weeks and months start from the Monday of the week count weeks/months ago through today.";

    /// <summary>
    /// Gets or sets the maximum number of tool-calling iterations per request.
    /// </summary>
    public int MaxIterations { get; set; } = 10;

    /// <summary>
    /// Gets or sets the conversation history memory settings.
    /// </summary>
    public MemoryOptions Memory { get; set; } = new();
}
