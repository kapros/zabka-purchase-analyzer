using System.ComponentModel;
using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Chat;
using ZabkaPurchaseAnalyzer.Core;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Builds an <see cref="AIAgent"/> backed by the provider selected in <see cref="AgentOptions"/>.
/// Providers are pluggable: the <c>Provider</c>, <c>Endpoint</c>, <c>Model</c> and <c>ApiKey</c>
/// settings come from <c>appsettings.json</c> (overridable via <c>ZABKA_AGENT__*</c> environment
/// variables), so a different model provider can be used without changing code.
/// </summary>
public sealed class AIAgentFactory : IAIAgentFactory
{
    private readonly AgentOptions _options;
    private readonly DatabaseTools _tools;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentFactory"/> class.
    /// </summary>
    /// <param name="options">The agent options describing the provider, endpoint, model and key.</param>
    /// <param name="tools">The database-reading tools exposed to the agent.</param>
    /// <param name="services">The service provider, supplied to the agent for service resolution.</param>
    public AIAgentFactory(AgentOptions options, DatabaseTools tools, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(services);

        _options = options;
        _tools = tools;
        _services = services;
    }

    /// <inheritdoc/>
    public AIAgent CreateAgent()
    {
        var chatClient = BuildChatClient();
        var loggerFactory = _services.GetRequiredService<ILoggerFactory>();

        var tools = new List<AITool>
        {
            AIFunctionFactory.Create((Func<string>)_tools.GetTotalSpend, new AIFunctionFactoryOptions
            {
                Name = "get_total_spend",
                Description = "Get the total amount spent across all receipts in the database."
            }),
            AIFunctionFactory.Create((Func<int, string>)_tools.GetRecentReceipts, new AIFunctionFactoryOptions
            {
                Name = "get_recent_receipts",
                Description = "Get the most recent receipts from the database."
            }),
            AIFunctionFactory.Create((Func<string, string, string>)_tools.GetReceiptsByDateRange, new AIFunctionFactoryOptions
            {
                Name = "get_receipts_by_date_range",
                Description = "Get receipts within a date range. from and to are yyyy-MM-dd dates."
            }),
        };

        return chatClient.AsAIAgent(
            instructions: _options.Instructions,
            name: "ZabkaPurchaseAnalyzerAgent",
            description: "An agent that reads Żabka purchase data from the local SQLite database.",
            tools: tools,
            loggerFactory: loggerFactory,
            services: _services);
    }

    private IChatClient BuildChatClient()
    {
        var provider = _options.Provider.ToLowerInvariant();

        if (provider == "openai")
        {
            ArgumentException.ThrowIfNullOrEmpty(_options.ApiKey);
            var openAiClient = new OpenAIClient(
                new ApiKeyCredential(_options.ApiKey),
                new OpenAIClientOptions { Endpoint = new Uri(_options.Endpoint) });
            return openAiClient.GetChatClient(_options.Model).AsIChatClient();
        }

        if (provider == "azureopenai")
        {
            throw new NotSupportedException(
                "Azure OpenAI is not wired up yet. Reference the Microsoft.Extensions.AI.Azure package " +
                "and add an AzureOpenAI client case to AIAgentFactory.BuildChatClient.");
        }

        if (provider == "ollama")
        {
            throw new NotSupportedException(
                "Ollama is not wired up yet. Reference the Microsoft.Extensions.AI.Ollama package " +
                "and add an Ollama client case to AIAgentFactory.BuildChatClient.");
        }

        throw new NotSupportedException(
            $"Agent provider '{provider}' is not supported. Supported providers: OpenAI, AzureOpenAI, Ollama. " +
            "Add the corresponding Microsoft.Extensions.AI provider package and a factory case to enable it.");
    }
}
