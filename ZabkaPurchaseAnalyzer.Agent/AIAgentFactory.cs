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
    private readonly SkillRegistry _skillRegistry;
    private readonly IServiceProvider _services;
    private readonly IMemory _memory;
    private readonly IFactMemory _factMemory;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentFactory"/> class.
    /// </summary>
    /// <param name="options">The agent options describing the provider, endpoint, model and key.</param>
    /// <param name="tools">The database-reading tools exposed to the agent.</param>
    /// <param name="skillRegistry">The skill registry used for progressive skill disclosure.</param>
    /// <param name="memory">The conversation memory service.</param>
    /// <param name="factMemory">The fact memory service.</param>
    /// <param name="services">The service provider, supplied to the agent for service resolution.</param>
    public AIAgentFactory(AgentOptions options, DatabaseTools tools, SkillRegistry skillRegistry, IMemory memory, IFactMemory factMemory, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(skillRegistry);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(services);

        _options = options;
        _tools = tools;
        _skillRegistry = skillRegistry;
        _memory = memory;
        _factMemory = factMemory;
        _services = services;
    }

    /// <inheritdoc/>
    public AIAgent CreateAgent(string? userQuery = null)
    {
        return CreateAgent(userQuery, sessionId: null);
    }

    /// <summary>
    /// Creates an <see cref="AIAgent"/> with optional conversation history memory.
    /// When <paramref name="sessionId"/> is provided and memory is enabled, recent
    /// conversation history is loaded and prepended to the system instructions.
    /// </summary>
    /// <param name="userQuery">The current user query.</param>
    /// <param name="sessionId">The session identifier for memory scoping, or <c>null</c> to disable memory for this agent.</param>
    public AIAgent CreateAgent(string? userQuery = null, string? sessionId = null)
    {
        var chatClient = BuildChatClient();
        var loggerFactory = _services.GetRequiredService<ILoggerFactory>();

        var tools = CreateTools(_tools);

        var instructions = _options.Instructions;

        // Load conversation history when memory is enabled and a session ID is provided.
        if (!string.IsNullOrEmpty(sessionId) && _memory.Enabled)
        {
            var historyBlock = _memory.GetHistoryBlockAsync(sessionId).GetAwaiter().GetResult();
            if (!string.IsNullOrWhiteSpace(historyBlock))
            {
                instructions = string.IsNullOrWhiteSpace(instructions)
                    ? historyBlock
                    : instructions + "\n\n" + historyBlock;
            }
        }

        // Load known facts when fact memory is enabled and a session ID is provided.
        if (!string.IsNullOrEmpty(sessionId) && _factMemory.Enabled)
        {
            var factsBlock = _factMemory.GetFactsBlockAsync(sessionId).GetAwaiter().GetResult();
            if (!string.IsNullOrWhiteSpace(factsBlock))
            {
                instructions = string.IsNullOrWhiteSpace(instructions)
                    ? factsBlock
                    : instructions + "\n\n" + factsBlock;
            }
        }

        var guidance = _skillRegistry.GetApplicableGuidance(userQuery);
        if (!string.IsNullOrWhiteSpace(guidance))
        {
            instructions = string.IsNullOrWhiteSpace(instructions)
                ? guidance
                : instructions + "\n\n" + guidance;
        }

        return chatClient.AsAIAgent(
            instructions: instructions,
            name: "ZabkaPurchaseAnalyzerAgent",
            description: "An agent that reads Żabka purchase data from the local SQLite database.",
            tools: tools.ToList(),
            loggerFactory: loggerFactory,
            services: _services);
    }

    /// <summary>
    /// Creates the <see cref="AITool"/> definitions exposed to the agent.
    /// </summary>
    /// <param name="databaseTools">The database tools instance backing the functions.</param>
    /// <returns>The list of AI tools.</returns>
    public static IReadOnlyList<AITool> CreateTools(DatabaseTools databaseTools)
    {
        ArgumentNullException.ThrowIfNull(databaseTools);

        return new List<AITool>
        {
            AIFunctionFactory.Create((Func<string, int, string>)databaseTools.GetReceiptsByDateRange, new AIFunctionFactoryOptions
            {
                Name = "get_receipts_by_date_range",
                Description = "Get receipts for a period. period is mandatory (day, days, week, weeks, month, months, or year). Singular (day, week, month, year) returns only that period; plural (days, weeks, months) returns from count periods ago through today."
            }),
            AIFunctionFactory.Create((Func<string, int, string>)databaseTools.GetTotalSpendByDateRange, new AIFunctionFactoryOptions
            {
                Name = "get_total_spend_by_date_range",
                Description = "Get total spend for a period using spend analytics. period is mandatory (day, days, week, weeks, month, months, or year). Singular (day, week, month, year) returns only that period; plural (days, weeks, months) returns from count periods ago through today."
            }),
            AIFunctionFactory.Create((Func<string, int, int, string>)databaseTools.GetMostPurchasedByDateRange, new AIFunctionFactoryOptions
            {
                Name = "get_most_purchased_by_date_range",
                Description = "Get the most frequently purchased products for a period. period is mandatory (day, days, week, weeks, month, months, or year). Singular (day, week, month, year) returns only that period; plural (days, weeks, months) returns from count periods ago through today."
            }),
            AIFunctionFactory.Create((Func<string>)databaseTools.GetDatabaseSchema, new AIFunctionFactoryOptions
            {
                Name = "get_database_schema",
                Description = "Get the schema of the SQLite database. Returns table names and column definitions."
            }),
            AIFunctionFactory.Create((Func<string, string>)databaseTools.ExecuteQuery, new AIFunctionFactoryOptions
            {
                Name = "execute_query",
                Description = "Execute an arbitrary SQL query against the database. Results are returned as a JSON array of objects. Each object has column names as keys. Use this tool for ad-hoc queries not covered by the specialized tools."
            }),
        };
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
            ArgumentException.ThrowIfNullOrEmpty(_options.Endpoint);
            var ollamaChatClient = new OllamaChatClient(new Uri(_options.Endpoint), _options.Model);
            return ollamaChatClient;
        }

        throw new NotSupportedException(
            $"Agent provider '{provider}' is not supported. Supported providers: OpenAI, AzureOpenAI, Ollama. " +
            "Add the corresponding Microsoft.Extensions.AI provider package and a factory case to enable it.");
    }
}
