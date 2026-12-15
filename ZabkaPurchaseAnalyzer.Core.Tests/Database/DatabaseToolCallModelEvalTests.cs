using System.ClientModel;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenAI;
using ZabkaPurchaseAnalyzer.Agent;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

/// <summary>
/// Model-based evaluation proving the agent pipeline invokes the database tool
/// (<see cref="DatabaseTools"/>) end-to-end with a real model provider.
///
/// This test is opt-in: it only runs when <c>ZABKA_AGENT__API_KEY</c> is set.
/// Without an API key it returns immediately so CI is not blocked and no model
/// calls are made by default.
///
/// Unlike <see cref="DatabaseToolCallEvalTests"/>, which uses a hand-rolled fake
/// chat client, this test sends the user query to a real model and observes
/// whether the model chooses to call the <c>get_total_spend</c> function tool.
/// </summary>
public sealed class DatabaseToolCallModelEvalTests
{
    [Fact]
    public async Task TotalSpendQuery_ShouldInvokeDbTool_WithRealModel()
    {
        // Opt out unless the caller explicitly opts in to model-based evals.
        var apiKey = Environment.GetEnvironmentVariable("ZABKA_AGENT__API_KEY");
        if (string.IsNullOrEmpty(apiKey))
        {
            return;
        }

        var provider = Environment.GetEnvironmentVariable("ZABKA_AGENT__PROVIDER") ?? "openai";
        var model = Environment.GetEnvironmentVariable("ZABKA_AGENT__MODEL") ?? "gpt-4o-mini";
        var endpoint = Environment.GetEnvironmentVariable("ZABKA_AGENT__ENDPOINT") ?? "https://api.openai.com/v1";

        // Arrange - seed a real SQLite database with one receipt worth 50.00 PLN.
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-db-model-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        try
        {
            new DbInitializer().Initialize(connectionString).IsOk.Should().BeTrue();

            var receiptRepository = new ReceiptRepository(connectionString);
            var receipt = new Receipt(
                DocumentNumber: 1002,
                StoreId: "K2",
                SaleTimestamp: new DateTimeOffset(2024, 2, 20, 14, 0, 0, TimeSpan.Zero),
                TotalGrosz: 5000,
                LineItems: new List<LineItem>
                {
                    new("Chleb", 2m, 1500, 3000, "szt", "B"),
                    new("Mleko", 1m, 2500, 2500, "l", "B")
                },
                Discounts: new List<Discount>());
            receiptRepository.Insert(receipt).IsOk.Should().BeTrue();

            var tools = new DatabaseTools(receiptRepository);
            var aiTools = new List<AITool>
            {
                AIFunctionFactory.Create((Func<string>)tools.GetTotalSpend, new AIFunctionFactoryOptions
                {
                    Name = "get_total_spend",
                    Description = "Get the total amount spent across all receipts in the database."
                }),
                AIFunctionFactory.Create((Func<int, string>)tools.GetRecentReceipts, new AIFunctionFactoryOptions
                {
                    Name = "get_recent_receipts",
                    Description = "Get the most recent receipts from the database."
                }),
                AIFunctionFactory.Create((Func<string, string, string>)tools.GetReceiptsByDateRange, new AIFunctionFactoryOptions
                {
                    Name = "get_receipts_by_date_range",
                    Description = "Get receipts within a date range. from and to are yyyy-MM-dd dates."
                }),
            };

            var services = new ServiceCollection().AddLogging().BuildServiceProvider();
            var loggerFactory = services.GetRequiredService<ILoggerFactory>();

            // Build a real model-backed chat client, wrapped by a recording delegating
            // client so we can observe the tool-calling loop without replacing the model.
            var realClient = BuildRealChatClient(provider, model, endpoint, apiKey);
            var leaf = new RecordingDelegatingChatClient(realClient);

            var agent = leaf.AsAIAgent(
                instructions: "You are a helpful assistant that reads purchase data from the database using the available tools.",
                name: "ZabkaPurchaseAnalyzerAgent",
                description: "An agent that reads Żabka purchase data from the local SQLite database.",
                tools: aiTools,
                loggerFactory: loggerFactory,
                services: services);

            var session = await agent.CreateSessionAsync(CancellationToken.None);

            // Act
            var response = await agent.RunAsync(
                new[] { new ChatMessage(ChatRole.User, "what is my total spend?") },
                session,
                new AgentRunOptions(),
                CancellationToken.None);
            // Assert - the recording wrapper must have seen at least two requests:
            // once for the initial tool call and once with the tool result fed back.
            leaf.Requests.Should().HaveCountGreaterOrEqualTo(2,
                "the agent must call the model once for the tool call and once with the tool result");

            var toolResults = leaf.Requests
                .SelectMany(req => req.OfType<ChatMessage>())
                .SelectMany(m => m.Contents)
                .OfType<FunctionResultContent>()
                .ToList();
            toolResults.Should().NotBeEmpty("the model must receive a FunctionResultContent after the db tool is invoked");

            // The tool result must reflect the computed total from the real database
            // (50.00 PLN), not a canned or hallucinated reply. The model generates its
            // own call ID, so we match on content rather than a fixed CallId.
            var matching = toolResults
                .Where(frc => frc.Result?.ToString() is { } text && text.Contains("50.00") && text.Contains("Total spend"))
                .ToList();
            matching.Should().NotBeEmpty(
                "at least one FunctionResultContent must carry the real computed total from the database");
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