using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZabkaPurchaseAnalyzer.Agent;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

/// <summary>
/// Evaluation harness proving the agent pipeline invokes the database tool
/// (<see cref="DatabaseTools"/>) end-to-end, instead of answering from a canned model response.
///
/// The leaf chat client is a deterministic recording fake (same hand-rolled fake convention
/// as <see cref="ZabkaPurchaseAnalyzer.Core.Scraping.NullScraper"/>): the agent can only reach
/// the database by actually invoking the <c>get_total_spend</c> function tool through the
/// <see cref="Microsoft.Extensions.AI.FunctionInvokingChatClient"/> middleware that
/// <see cref="Microsoft.Agents.AI.ChatClientAgent"/> installs.
/// </summary>
public sealed class DatabaseToolCallEvalTests
{
    [Fact]
    public async Task TotalSpendQuery_ShouldInvokeDbTool_AndReturnComputedTotal()
    {
        // Arrange - seed a real SQLite database with one receipt worth 50.00 PLN.
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-db-tool-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        try
        {
            new DbInitializer().Initialize(connectionString).IsOk.Should().BeTrue();

            var receiptRepository = new ReceiptRepository(connectionString);
            var receipt = new Receipt(
                DocumentNumber: 1001,
                StoreId: "K1",
                SaleTimestamp: new DateTimeOffset(2024, 1, 15, 10, 30, 0, TimeSpan.Zero),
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

            // Leaf chat client: scripted to request the get_total_spend tool, then answer.
            var leaf = new RecordingFakeChatClient();
            leaf.QueueResponse(
                new ChatMessage(ChatRole.Assistant, new List<AIContent>
                {
                    new FunctionCallContent("call-total-spend", "get_total_spend", new Dictionary<string, object>())
                }));
            leaf.QueueResponse(
                new ChatMessage(ChatRole.Assistant, "Here is your total spend."));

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

            // Assert - the harness must have fed a tool result back to the leaf client,
            // proving FunctionInvokingChatClient actually invoked the db tool.
            leaf.Requests.Should().HaveCountGreaterOrEqualTo(2,
                "the agent must call the leaf client once for the tool call and once with the tool result");

            var toolResults = leaf.Requests
                .SelectMany(req => req.OfType<ChatMessage>())
                .SelectMany(m => m.Contents)
                .OfType<FunctionResultContent>()
                .ToList();
            toolResults.Should().NotBeEmpty("the harness must return a FunctionResultContent after invoking the db tool");
            toolResults.Should().ContainSingle(frc => frc.CallId == "call-total-spend");

            // Assert - the value produced by the db tool must reflect the computed total from
            // the database (50.00 PLN), not a canned reply. The FunctionResultContent carries
            // the actual return value of GetTotalSpend.
            var totalSpendResult = toolResults.Should().ContainSingle(frc => frc.CallId == "call-total-spend").Subject;
            totalSpendResult.Result.Should().NotBeNull();
            var resultText = totalSpendResult.Result!.ToString()!;
            resultText.Should().Contain("50.00");
            resultText.Should().Contain("Total spend");
        }
        finally
        {
            try { File.Delete(dbPath); }
            catch { /* best-effort cleanup */ }
        }
    }
}

/// <summary>
/// Deterministic recording fake chat client. Records every request it receives and returns
/// responses from a queue in FIFO order. No external model or Moq involved.
/// </summary>
internal sealed class RecordingFakeChatClient : IChatClient
{
    private readonly List<IReadOnlyList<ChatMessage>> _requests = new();
    private readonly Queue<IReadOnlyList<ChatMessage>> _scriptedResponses = new();

    public IReadOnlyList<IReadOnlyList<ChatMessage>> Requests => _requests;

    public void QueueResponse(params ChatMessage[] messages)
        => _scriptedResponses.Enqueue(messages);

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        _requests.Add(messages.ToList());
        var response = _scriptedResponses.TryDequeue(out var scripted)
            ? scripted
            : Array.Empty<ChatMessage>();
        return Task.FromResult(new ChatResponse(response.ToArray()));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var message in response.Messages)
        {
            yield return new ChatResponseUpdate { Role = message.Role, Contents = message.Contents };
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
