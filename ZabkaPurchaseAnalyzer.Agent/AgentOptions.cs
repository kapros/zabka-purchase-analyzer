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
    public string Instructions { get; set; } = "You are a helpful assistant.";

    /// <summary>
    /// Gets or sets the maximum number of tool-calling iterations per request.
    /// </summary>
    public int MaxIterations { get; set; } = 10;
}
