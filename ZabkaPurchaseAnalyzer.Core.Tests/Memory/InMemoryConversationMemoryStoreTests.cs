using FluentAssertions;
using ZabkaPurchaseAnalyzer.Agent;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Memory;

/// <summary>
/// Tests for <see cref="InMemoryConversationMemoryStore"/>.
/// </summary>
public class InMemoryConversationMemoryStoreTests
{
    [Fact]
    public async Task GetHistory_ReturnsEmpty_WhenNoEntries()
    {
        var store = new InMemoryConversationMemoryStore();

        var result = await store.GetHistoryAsync("session-1", 10);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Append_ThenGetHistory_ReturnsEntriesOldestToNewest()
    {
        var store = new InMemoryConversationMemoryStore();

        await store.AppendAsync("session-1", new MemoryEntry("user", "hello", DateTimeOffset.UtcNow));
        await store.AppendAsync("session-1", new MemoryEntry("assistant", "hi there", DateTimeOffset.UtcNow.AddSeconds(1)));
        await store.AppendAsync("session-1", new MemoryEntry("user", "how are you?", DateTimeOffset.UtcNow.AddSeconds(2)));

        var result = await store.GetHistoryAsync("session-1", 10);

        result.Should().HaveCount(3);
        result[0].Role.Should().Be("user");
        result[0].Content.Should().Be("hello");
        result[1].Role.Should().Be("assistant");
        result[1].Content.Should().Be("hi there");
        result[2].Role.Should().Be("user");
        result[2].Content.Should().Be("how are you?");
    }

    [Fact]
    public async Task GetHistory_RespectsMaxTurns()
    {
        var store = new InMemoryConversationMemoryStore();

        await store.AppendAsync("session-1", new MemoryEntry("user", "turn 1", DateTimeOffset.UtcNow));
        await store.AppendAsync("session-1", new MemoryEntry("assistant", "reply 1", DateTimeOffset.UtcNow.AddSeconds(1)));
        await store.AppendAsync("session-1", new MemoryEntry("user", "turn 2", DateTimeOffset.UtcNow.AddSeconds(2)));
        await store.AppendAsync("session-1", new MemoryEntry("assistant", "reply 2", DateTimeOffset.UtcNow.AddSeconds(3)));

        var result = await store.GetHistoryAsync("session-1", 2);

        result.Should().HaveCount(2);
        result[0].Content.Should().Be("turn 2");
        result[1].Content.Should().Be("reply 2");
    }

    [Fact]
    public async Task SessionsAreIsolated()
    {
        var store = new InMemoryConversationMemoryStore();

        await store.AppendAsync("session-a", new MemoryEntry("user", "from A", DateTimeOffset.UtcNow));
        await store.AppendAsync("session-b", new MemoryEntry("user", "from B", DateTimeOffset.UtcNow));

        var a = await store.GetHistoryAsync("session-a", 10);
        var b = await store.GetHistoryAsync("session-b", 10);

        a.Should().HaveCount(1);
        a[0].Content.Should().Be("from A");
        b.Should().HaveCount(1);
        b[0].Content.Should().Be("from B");
    }

    [Fact]
    public async Task Clear_RemovesSession()
    {
        var store = new InMemoryConversationMemoryStore();

        await store.AppendAsync("session-1", new MemoryEntry("user", "hello", DateTimeOffset.UtcNow));
        await store.ClearAsync("session-1");

        var result = await store.GetHistoryAsync("session-1", 10);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Clear_DoesNotAffectOtherSessions()
    {
        var store = new InMemoryConversationMemoryStore();

        await store.AppendAsync("session-a", new MemoryEntry("user", "from A", DateTimeOffset.UtcNow));
        await store.AppendAsync("session-b", new MemoryEntry("user", "from B", DateTimeOffset.UtcNow));
        await store.ClearAsync("session-a");

        var a = await store.GetHistoryAsync("session-a", 10);
        var b = await store.GetHistoryAsync("session-b", 10);

        a.Should().BeEmpty();
        b.Should().HaveCount(1);
    }
}