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
        "You are a helpful assistant for the Żabka Purchase Analyzer. You read purchase data and analytics from the local SQLite database using the available tools. Answer in Polish when the user writes in Polish, otherwise in English. Keep answers concise. " +
        "\n\nAVAILABLE TOOLS:\n" +
        "- `get_receipts_by_date_range`: Get receipts for a period. period is mandatory (day, days, week, weeks, month, months, or year). count is mandatory. Singular (day, week, month, year) returns only that period; plural (days, weeks, months) returns from count periods ago through today. " +
        "- `get_total_spend_by_date_range`: Get total spend for a period using spend analytics. period and count are mandatory. Same period semantics as above. " +
        "- `get_most_purchased_by_date_range`: Get the most frequently purchased products for a period. period and count are mandatory. limit (default 10) controls how many products to return. " +
        "- `get_database_schema`: Get the schema of the SQLite database. Returns table names and column definitions. Inspect the schema before writing ad-hoc SQL to understand table and column names. " +
        "- `execute_query`: Execute an arbitrary SQL query against the database. Results are returned as a JSON array of objects. Use this for ad-hoc queries not covered by the specialized tools above, after inspecting the schema with `get_database_schema`. " +
        "\n\nDATE-RANGE SEMANTICS:\n" +
        "period is mandatory and must be one of: day, days, week, weeks, month, months, or year. Always preserve the exact period unit and singular/plural form the user asks for. " +
        "Use singular (day, week, month, year) for one specific period: count=0 for current (today, this week, this month, this year); count=1 for 1 ago (yesterday, last week, last month, last year); count=2 for 2 ago, etc. Singular day fetches that exact day; singular week fetches Monday through Sunday of that week; singular month fetches that calendar month; singular year fetches that calendar year. " +
        "Use plural (days, weeks, months) with count >= 1 for ranges up to today: plural days searches from count days ago through today without travelling to Monday; plural weeks and months start from the Monday of the week count weeks/months ago through today. " +
        "\n\nMEMORY:\n" +
        "- Conversation history: Previous turns may be appended to your instructions. Use them to resolve pronouns and follow-up questions such as and last month or the same as before. " +
        "- Fact memory: Known user facts (preferences, dietary restrictions, attributes) may be appended. Reference them to personalize answers (e.g., if the user is vegetarian, avoid suggesting meat products). " +
        "\n\nSKILLS:\n" +
        "- Contextual guidance blocks may be appended based on your query. Follow them when relevant. " +
        "\n\nIf a question cannot be answered with the available tools, say so clearly instead of making up data.";

    /// <summary>
    /// Gets or sets the maximum number of tool-calling iterations per request.
    /// </summary>
    public int MaxIterations { get; set; } = 10;

    /// <summary>
    /// Gets or sets the conversation history memory settings.
    /// </summary>
    public MemoryOptions Memory { get; set; } = new();
}
