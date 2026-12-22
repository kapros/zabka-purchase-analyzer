using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Agent;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Memory;

/// <summary>
/// Tests for <see cref="SqliteFactMemoryStore"/> verifying disk persistence
/// and in-session caching behavior.
/// </summary>
public class SqliteFactMemoryStoreTests : IAsyncLifetime
{
    private readonly string _dbPath;
    private readonly string _connectionString;
    private SqliteConnection _connection = null!;

    public SqliteFactMemoryStoreTests()
    {
        _dbPath = Path.GetTempFileName();
        File.Delete(_dbPath);
        _connectionString = $"Data Source={_dbPath}";
    }

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection($"Data Source={_dbPath};Mode=ReadWriteCreate;Cache=Shared");
        await _connection.OpenAsync();
        using var command = _connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS agent_facts (
                session_id TEXT NOT NULL,
                fact_key TEXT NOT NULL,
                fact_value TEXT NOT NULL,
                confidence REAL NOT NULL DEFAULT 1.0,
                source_turn INTEGER NOT NULL,
                updated_at TEXT NOT NULL,
                PRIMARY KEY (session_id, fact_key)
            );
            CREATE INDEX IF NOT EXISTS idx_agent_facts_session ON agent_facts(session_id);";
        command.ExecuteNonQuery();
    }

    public async Task DisposeAsync()
    {
        if (_connection != null)
        {
            await _connection.CloseAsync();
            _connection.Dispose();
        }
        try { File.Delete(_dbPath); } catch { }
    }

    [Fact]
    public async Task Upsert_ThenGetFacts_ReturnsFactsOrderedByUpdatedAtDescending()
    {
        await using var store = new SqliteFactMemoryStore(_connectionString, "agent_facts");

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
    public async Task FactsPersistAcrossStoreInstances()
    {
        // First store instance: append data.
        await using (var store1 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store1.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        }

        // Second store instance: should load from disk.
        await using (var store2 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            var result = await store2.GetFactsAsync("session-1", 10);

            result.Should().HaveCount(1);
            result[0].FactValue.Should().Be("vegetarian");
        }
    }

    [Fact]
    public async Task GetFacts_LoadsFromDiskOnCacheMiss()
    {
        // Pre-populate disk directly.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO agent_facts (session_id, fact_key, fact_value, confidence, source_turn, updated_at)
            VALUES (@sessionId, 'diet', 'vegetarian', 0.9, 0, @updatedAt)";
        cmd.Parameters.AddWithValue("@sessionId", "session-1");
        cmd.Parameters.AddWithValue("@updatedAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();

        await using var store = new SqliteFactMemoryStore(_connectionString, "agent_facts");

        var result = await store.GetFactsAsync("session-1", 10);

        result.Should().HaveCount(1);
        result[0].FactValue.Should().Be("vegetarian");
    }

    [Fact]
    public async Task GetFacts_RespectsMaxFacts()
    {
        await using var store = new SqliteFactMemoryStore(_connectionString, "agent_facts");

        await store.UpsertFactAsync("session-1", new FactEntry("fact1", "value1", 0.9, 0, DateTimeOffset.UtcNow));
        await store.UpsertFactAsync("session-1", new FactEntry("fact2", "value2", 0.9, 1, DateTimeOffset.UtcNow.AddSeconds(1)));
        await store.UpsertFactAsync("session-1", new FactEntry("fact3", "value3", 0.9, 2, DateTimeOffset.UtcNow.AddSeconds(2)));

        var result = await store.GetFactsAsync("session-1", 2);

        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task SessionsAreIsolated()
    {
        await using var store = new SqliteFactMemoryStore(_connectionString, "agent_facts");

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
    public async Task Upsert_UpdatesExistingFactByKey()
    {
        await using (var store1 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store1.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        }

        await using (var store2 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store2.UpsertFactAsync("session-1", new FactEntry("diet", "pescatarian", 0.95, 1, DateTimeOffset.UtcNow.AddSeconds(1)));
        }

        await using (var store3 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            var result = await store3.GetFactsAsync("session-1", 10);
            result.Should().HaveCount(1);
            result[0].FactValue.Should().Be("pescatarian");
            result[0].Confidence.Should().Be(0.95);
        }
    }

    [Fact]
    public async Task RemoveFact_RemovesSpecificFact()
    {
        await using (var store1 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store1.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
            await store1.UpsertFactAsync("session-1", new FactEntry("preference", "bread", 0.8, 1, DateTimeOffset.UtcNow.AddSeconds(1)));
        }

        await using (var store2 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store2.RemoveFactAsync("session-1", "diet");
        }

        await using (var store3 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            var result = await store3.GetFactsAsync("session-1", 10);
            result.Should().HaveCount(1);
            result[0].FactKey.Should().Be("preference");
        }
    }

    [Fact]
    public async Task Clear_RemovesSessionFromDisk()
    {
        await using (var store1 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store1.UpsertFactAsync("session-1", new FactEntry("diet", "vegetarian", 0.9, 0, DateTimeOffset.UtcNow));
        }

        await using (var store2 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            await store2.ClearAsync("session-1");
        }

        await using (var store3 = new SqliteFactMemoryStore(_connectionString, "agent_facts"))
        {
            var result = await store3.GetFactsAsync("session-1", 10);
            result.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task GetFacts_ReturnsEmpty_WhenNoEntries()
    {
        await using var store = new SqliteFactMemoryStore(_connectionString, "agent_facts");

        var result = await store.GetFactsAsync("nonexistent", 10);

        result.Should().BeEmpty();
    }
}