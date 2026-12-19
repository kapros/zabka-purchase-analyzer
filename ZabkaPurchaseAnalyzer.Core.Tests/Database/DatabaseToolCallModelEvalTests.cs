using System.ClientModel;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenAI;
using ZabkaPurchaseAnalyzer.Agent;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using FluentAssertions;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

/// <summary>
/// Model-based evaluations proving the agent pipeline invokes each database tool
/// (<see cref="DatabaseTools"/>) end-to-end with a real model provider.
///
/// These tests are opt-in: they only run when <c>ZABKA_AGENT__API_KEY</c> is set.
/// Without an API key they return immediately so CI is not blocked and no model
/// calls are made by default.
///
/// Unlike <see cref="DatabaseToolCallEvalTests"/>, which uses a hand-rolled fake
/// chat client, these tests send user queries to a real model and observe whether
/// the model chooses to call the expected function tools and receives real DB output.
/// </summary>
public sealed class DatabaseToolCallModelEvalTests
{
    [Fact]
    public async Task TotalSpendQuery_ShouldInvokeDbTool_WithRealModel()
    {
        var today = DatePeriodHelpers.WarsawToday();
        var receipt = new Receipt(
            DocumentNumber: 1002,
            StoreId: "K2",
            SaleTimestamp: DatePeriodHelpers.StartOfWarsawDay(today).AddHours(14),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>
            {
                new("Chleb", 2m, 1500, 3000, "szt", "B"),
                new("Mleko", 1m, 2500, 2500, "l", "B")
            },
            Discounts: new List<Discount>());

        var resultText = await RunModelEvalAsync(
            userPrompt: "what is my total spend this month?",
            expectedToolName: "get_total_spend_by_date_range",
            receipt);

        if (resultText is null)
        {
            return;
        }

        resultText.Should().Contain("50.00");
        resultText.Should().Contain("Total spend");
    }

    [Fact]
    public async Task ReceiptsQuery_ShouldInvokeDbTool_WithRealModel()
    {
        var today = DatePeriodHelpers.WarsawToday();
        var receipt = new Receipt(
            DocumentNumber: 1003,
            StoreId: "K2",
            SaleTimestamp: DatePeriodHelpers.StartOfWarsawDay(today).AddHours(12),
            TotalGrosz: 3500,
            LineItems: new List<LineItem>
            {
                new("Chleb", 2m, 1500, 3000, "szt", "B"),
                new("Woda", 1m, 500, 500, "szt", "B")
            },
            Discounts: new List<Discount>());

        var resultText = await RunModelEvalAsync(
            userPrompt: "show me my receipts from today",
            expectedToolName: "get_receipts_by_date_range",
            receipt);

        if (resultText is null)
        {
            return;
        }

        resultText.Should().Contain("35.00 PLN");
        resultText.Should().Contain("Chleb");
    }

    [Fact]
    public async Task MostPurchasedQuery_ShouldInvokeDbTool_WithRealModel()
    {
        var today = DatePeriodHelpers.WarsawToday();
        var receipt1 = new Receipt(
            DocumentNumber: 1004,
            StoreId: "K2",
            SaleTimestamp: DatePeriodHelpers.StartOfWarsawDay(today.AddDays(-1)).AddHours(10),
            TotalGrosz: 3000,
            LineItems: new List<LineItem>
            {
                new("Chleb", 3m, 1000, 3000, "szt", "B")
            },
            Discounts: new List<Discount>());

        var receipt2 = new Receipt(
            DocumentNumber: 1005,
            StoreId: "K2",
            SaleTimestamp: DatePeriodHelpers.StartOfWarsawDay(today).AddHours(15),
            TotalGrosz: 2500,
            LineItems: new List<LineItem>
            {
                new("Chleb", 2m, 1000, 2000, "szt", "B"),
                new("Mleko", 1m, 500, 500, "l", "B")
            },
            Discounts: new List<Discount>());

        var resultText = await RunModelEvalAsync(
            userPrompt: "what are my most purchased products in the last 5 days?",
            expectedToolName: "get_most_purchased_by_date_range",
            receipt1,
            receipt2);

        if (resultText is null)
        {
            return;
        }

        resultText.Should().Contain("Chleb");
        resultText.Should().Contain("5");
    }

    private static async Task<string?> RunModelEvalAsync(
        string userPrompt,
        string expectedToolName,
        params Receipt[] receipts)
    {
        // Opt out unless the caller explicitly opts in to model-based evals.
        var apiKey = Environment.GetEnvironmentVariable("ZABKA_AGENT__API_KEY");
        if (string.IsNullOrEmpty(apiKey))
        {
            return null;
        }

        var provider = Environment.GetEnvironmentVariable("ZABKA_AGENT__PROVIDER") ?? "openai";
        var model = Environment.GetEnvironmentVariable("ZABKA_AGENT__MODEL") ?? "gpt-4o-mini";
        var endpoint = Environment.GetEnvironmentVariable("ZABKA_AGENT__ENDPOINT") ?? "https://api.openai.com/v1";

        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-db-model-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        try
        {
            new DbInitializer().Initialize(connectionString).IsOk.Should().BeTrue();

            var receiptRepository = new ReceiptRepository(connectionString);
            foreach (var receipt in receipts)
            {
                receiptRepository.Insert(receipt).IsOk.Should().BeTrue();
            }

            var tools = new DatabaseTools(
                connectionString,
                receiptRepository,
                new SpendAnalytics(connectionString),
                new ProductFrequency(connectionString));
            var aiTools = AIAgentFactory.CreateTools(tools).ToList();

            var services = new ServiceCollection().AddLogging().BuildServiceProvider();
            var loggerFactory = services.GetRequiredService<ILoggerFactory>();

            var realClient = BuildRealChatClient(provider, model, endpoint, apiKey);
            var leaf = new RecordingDelegatingChatClient(realClient);

            var agent = leaf.AsAIAgent(
                instructions: new AgentOptions().Instructions,
                name: "ZabkaPurchaseAnalyzerAgent",
                description: "An agent that reads Żabka purchase data from the local SQLite database.",
                tools: aiTools,
                loggerFactory: loggerFactory,
                services: services);

            var session = await agent.CreateSessionAsync(CancellationToken.None);

            await agent.RunAsync(
                new[] { new ChatMessage(ChatRole.User, userPrompt) },
                session,
                new AgentRunOptions(),
                CancellationToken.None);

            leaf.Requests.Should().HaveCountGreaterOrEqualTo(2,
                "the agent must call the model once for the tool call and once with the tool result");

            var allContents = leaf.Requests
                .SelectMany(req => req.OfType<ChatMessage>())
                .SelectMany(m => m.Contents)
                .ToList();

            var matchingCalls = allContents
                .OfType<FunctionCallContent>()
                .Where(fcc => fcc.Name == expectedToolName)
                .Select(fcc => fcc.CallId)
                .ToHashSet();
            matchingCalls.Should().NotBeEmpty(
                $"the model should invoke '{expectedToolName}' for prompt '{userPrompt}'");

            var toolResults = allContents
                .OfType<FunctionResultContent>()
                .Where(frc => matchingCalls.Contains(frc.CallId))
                .ToList();
            toolResults.Should().NotBeEmpty(
                "the model must receive a FunctionResultContent after the expected db tool is invoked");

            var resultText = toolResults.Last().Result?.ToString();
            resultText.Should().NotBeNullOrWhiteSpace();
            return resultText!;
        }
        finally
        {
            try { File.Delete(dbPath); }
            catch { /* best-effort cleanup */ }
        }
    }

    private static IChatClient BuildRealChatClient(string provider, string model, string endpoint, string apiKey)
    {
        if (provider.Equals("openai", StringComparison.OrdinalIgnoreCase))
        {
            var openAiClient = new OpenAIClient(
                new ApiKeyCredential(apiKey),
                new OpenAIClientOptions { Endpoint = new Uri(endpoint) });
            return openAiClient.GetChatClient(model).AsIChatClient();
        }

        if (provider.Equals("ollama", StringComparison.OrdinalIgnoreCase))
        {
            return new OllamaChatClient(new Uri(endpoint), model);
        }

        throw new NotSupportedException($"Agent provider '{provider}' is not supported for model-based evals.");
    }
}

/// <summary>
/// A delegating <see cref="IChatClient"/> that records every request it receives and
/// forwards it to an inner client. Used to observe model-based agent behavior without
/// replacing the model.
/// </summary>
internal sealed class RecordingDelegatingChatClient : IChatClient, IDisposable
{
    private readonly IChatClient _inner;
    private readonly List<IReadOnlyList<ChatMessage>> _requests = new();

    public IReadOnlyList<IReadOnlyList<ChatMessage>> Requests => _requests;

    public RecordingDelegatingChatClient(IChatClient inner)
    {
        _inner = inner;
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        _requests.Add(messages.ToList());
        return _inner.GetResponseAsync(messages, options, cancellationToken);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _requests.Add(messages.ToList());
        await foreach (var update in _inner.GetStreamingResponseAsync(messages, options, cancellationToken)
            .ConfigureAwait(false))
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => _inner.GetService(serviceType, serviceKey);

    public void Dispose()
    {
        if (_inner is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
