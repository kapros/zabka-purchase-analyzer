using FluentAssertions;
using ZabkaPurchaseAnalyzer.Agent;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Memory;

/// <summary>
/// Tests for <see cref="InMemoryFactMemoryStore"/>.
/// </summary>
public class InMemoryFactMemoryStoreTests
{
    [Fact]
    public async Task GetFacts_ReturnsEmpty_WhenNoEntries()
    {
        var store = new InMemoryFactMemoryStore();

        var result = await store.GetFactsAsync("session-1", 10);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Upsert_ThenGetFacts_ReturnsFactsOrderedByUpdatedAtDescending()
    {
        var store = new InMemoryFactMemoryStore();

        await store.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        await store.UpsertFactAsync("session-1", new FactEntry("preference", "bread", 0.8, 1, DateTimeOffset.UtcNow.AddSeconds(1)));

        var result = await store.GetFactsAsync("session-1", 10);

        result.Should().HaveCount(2);
        result[0].FactKey.Should().Be("preference");
        result[0].FactValue.Should().Be("bread");
        result[1].FactKey.Should().Be("diet");
        result[1].FactValue.Should().Be("vegetarian");
    }

    [Fact]
    public async Task Upsert_RespectsMaxFacts()
    {
        var store = new InMemoryFactMemoryStore();

        await store.UpsertFactAsync("session-1", new FactEntry("fact1", "value1", 0.9, 0, DateTimeOffset.UtcNow));
        await store.UpsertFactAsync("session-1", new FactEntry("fact2", "value2", 0.9, 1, DateTimeOffset.UtcNow.AddSeconds(1)));
        await store.UpsertFactAsync("session-1", new FactEntry("fact3", "value3", 0.9, 2, DateTimeOffset.UtcNow.AddSeconds(2)));

        var result = await store.GetFactsAsync("session-1", 2);

        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task Upsert_UpdatesExistingFactByKey()
    {
        var store = new InMemoryFactMemoryStore();

        await store.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        await store.UpsertFactAsync("session-1", new FactEntry("diet", "pescatarian", 0.95, 1, DateTimeOffset.UtcNow.AddSeconds(1)));

        var result = await store.GetFactsAsync("session-1", 10);

        result.Should().HaveCount(1);
        result[0].FactValue.Should().Be("pescatarian");
        result[0].Confidence.Should().Be(0.95);
    }

    [Fact]
    public async Task SessionsAreIsolated()
    {
        var store = new InMemoryFactMemoryStore();

        await store.UpsertFactAsync("session-a", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        await store.UpsertFactAsync("session-b", new FactEntry("diet", "meat", 0.9, 0, DateTimeOffset.UtcNow));

        var a = await store.GetFactsAsync("session-a", 10);
        var b = await store.GetFactsAsync("session-b", 10);

        a.Should().HaveCount(1);
        a[0].FactValue.Should().Be("vegetarian");
        b.Should().HaveCount(1);
        b[0].FactValue.Should().Be("meat");
    }

    [Fact]
    public async Task RemoveFact_RemovesSpecificFact()
    {
        var store = new InMemoryFactMemoryStore();

        await store.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        await store.UpsertFactAsync("session-1", new FactEntry("preference", "bread", 0.8, 1, DateTimeOffset.UtcNow.AddSeconds(1)));
        await store.RemoveFactAsync("session-1", "diet");

        var result = await store.GetFactsAsync("session-1", 10);

        result.Should().HaveCount(1);
        result[0].FactKey.Should().Be("preference");
    }

    [Fact]
    public async Task Clear_RemovesSession()
    {
        var store = new InMemoryFactMemoryStore();

        await store.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        await store.ClearAsync("session-1");

        var result = await store.GetFactsAsync("session-1", 10);

        result.Should().BeEmpty();
    }
}