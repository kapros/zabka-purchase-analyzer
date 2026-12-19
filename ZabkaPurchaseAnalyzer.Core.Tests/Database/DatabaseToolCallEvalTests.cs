using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZabkaPurchaseAnalyzer.Agent;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Domain;
using FluentAssertions;
using Xunit;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

/// <summary>
/// Evaluation harness proving the agent pipeline invokes each database tool
/// (<see cref="DatabaseTools"/>) end-to-end, instead of answering from a canned model response.
///
/// The leaf chat client is a deterministic recording fake (same hand-rolled fake convention
/// as <see cref="ZabkaPurchaseAnalyzer.Core.Scraping.NullScraper"/>): the agent can only reach
/// the database by actually invoking the function tool through the
/// <see cref="Microsoft.Extensions.AI.FunctionInvokingChatClient"/> middleware that
/// <see cref="Microsoft.Agents.AI.ChatClientAgent"/> installs.
/// </summary>
public sealed class DatabaseToolCallEvalTests
{
    private static readonly DateOnly AnchorToday = new(2026, 12, 17);

    private static DateTimeOffset WarsawAt(DateOnly date, int hour, int minute)
    {
        var dt = date.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Unspecified);
        return new DateTimeOffset(dt, WarsawTime.TimeZone.GetUtcOffset(dt));
    }

    [Fact]
    public async Task TotalSpendQuery_ShouldInvokeDbTool_AndReturnComputedTotal()
    {
        var receipt = new Receipt(
            DocumentNumber: 1001,
            StoreId: "K1",
            SaleTimestamp: WarsawAt(AnchorToday, 10, 30),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>
            {
                new("Chleb", 2m, 1500, 3000, "szt", "B"),
                new("Mleko", 1m, 2500, 2500, "l", "B")
            },
            Discounts: new List<Discount>());

        var resultText = await RunToolEvalAsync(
            userPrompt: "what is my total spend this month?",
            callId: "call-total-spend",
            toolName: "get_total_spend_by_date_range",
            arguments: new Dictionary<string, object?> { ["period"] = "month", ["count"] = 0 },
            finalAssistantReply: "Here is your total spend.",
            receipt);

        resultText.Should().Contain("50.00");
        resultText.Should().Contain("Total spend");
    }

    [Fact]
    public async Task ReceiptsQuery_ShouldInvokeDbTool_AndReturnMatchingReceipts()
    {
        var inRangeReceipt = new Receipt(
            DocumentNumber: 1002,
            StoreId: "K1",
            SaleTimestamp: WarsawAt(AnchorToday.AddDays(-1), 12, 15),
            TotalGrosz: 5000,
            LineItems: new List<LineItem>
            {
                new("Chleb", 2m, 1500, 3000, "szt", "B"),
                new("Mleko", 1m, 2000, 2000, "l", "B")
            },
            Discounts: new List<Discount>());

        var outOfRangeReceipt = new Receipt(
            DocumentNumber: 1003,
            StoreId: "K1",
            SaleTimestamp: WarsawAt(AnchorToday, 9, 0),
            TotalGrosz: 9900,
            LineItems: new List<LineItem>
            {
                new("Kawa", 1m, 9900, 9900, "szt", "B")
            },
            Discounts: new List<Discount>());

        var resultText = await RunToolEvalAsync(
            userPrompt: "show me my receipts from yesterday",
            callId: "call-receipts",
            toolName: "get_receipts_by_date_range",
            arguments: new Dictionary<string, object?> { ["period"] = "day", ["count"] = 1 },
            finalAssistantReply: "Here are your receipts from yesterday.",
            inRangeReceipt,
            outOfRangeReceipt);

        resultText.Should().Contain("50.00 PLN");
        resultText.Should().Contain("Chleb x2");
        resultText.Should().Contain("Mleko x1");
        resultText.Should().NotContain("99.00");
        resultText.Should().NotContain("Kawa");
    }

    [Fact]
    public async Task MostPurchasedQuery_ShouldInvokeDbTool_AndReturnRankedProducts()
    {
        var receipt1 = new Receipt(
            DocumentNumber: 1004,
            StoreId: "K1",
            SaleTimestamp: WarsawAt(AnchorToday.AddDays(-2), 11, 0),
            TotalGrosz: 4000,
            LineItems: new List<LineItem>
            {
                new("Chleb", 3m, 1000, 3000, "szt", "B"),
                new("Mleko", 2m, 500, 1000, "l", "B")
            },
            Discounts: new List<Discount>());

        var receipt2 = new Receipt(
            DocumentNumber: 1005,
            StoreId: "K1",
            SaleTimestamp: WarsawAt(AnchorToday, 16, 0),
            TotalGrosz: 2000,
            LineItems: new List<LineItem>
            {
                new("Chleb", 2m, 1000, 2000, "szt", "B")
            },
            Discounts: new List<Discount>());

        var oldReceipt = new Receipt(
            DocumentNumber: 1006,
            StoreId: "K1",
            SaleTimestamp: WarsawAt(AnchorToday.AddDays(-20), 10, 0),
            TotalGrosz: 9000,
            LineItems: new List<LineItem>
            {
                new("Kawa", 10m, 900, 9000, "szt", "B")
            },
            Discounts: new List<Discount>());

        var resultText = await RunToolEvalAsync(
            userPrompt: "what did I buy most often in the last 5 days?",
            callId: "call-most-purchased",
            toolName: "get_most_purchased_by_date_range",
            arguments: new Dictionary<string, object?> { ["period"] = "days", ["count"] = 5, ["limit"] = 2 },
            finalAssistantReply: "Here are your most purchased products.",
            receipt1,
            receipt2,
            oldReceipt);

        resultText.Should().Contain("1. Chleb: 5");
        resultText.Should().Contain("2. Mleko: 2");
        resultText.Should().NotContain("Kawa");
    }

    private static async Task<string> RunToolEvalAsync(
        string userPrompt,
        string callId,
        string toolName,
        IDictionary<string, object?> arguments,
        string finalAssistantReply,
        params Receipt[] receipts)
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"test-db-tool-{Guid.NewGuid()}.db");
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
                new ProductFrequency(connectionString),
                () => AnchorToday);
            var aiTools = AIAgentFactory.CreateTools(tools).ToList();

            var services = new ServiceCollection().AddLogging().BuildServiceProvider();
            var loggerFactory = services.GetRequiredService<ILoggerFactory>();

            var leaf = new RecordingFakeChatClient();
            leaf.QueueResponse(
                new ChatMessage(ChatRole.Assistant, new List<AIContent>
                {
                    new FunctionCallContent(callId, toolName, arguments)
                }));
            leaf.QueueResponse(
                new ChatMessage(ChatRole.Assistant, finalAssistantReply));

            var agent = leaf.AsAIAgent(
                instructions: "You are a helpful assistant that reads purchase data from the database using the available tools.",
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
                "the agent must call the leaf client once for the tool call and once with the tool result");

            var toolResults = leaf.Requests
                .SelectMany(req => req.OfType<ChatMessage>())
                .SelectMany(m => m.Contents)
                .OfType<FunctionResultContent>()
                .ToList();
            toolResults.Should().NotBeEmpty("the harness must return a FunctionResultContent after invoking the db tool");

            var matchingResult = toolResults.Should().ContainSingle(frc => frc.CallId == callId).Subject;
            matchingResult.Result.Should().NotBeNull();
            return matchingResult.Result!.ToString()!;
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
