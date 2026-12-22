using FluentAssertions;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Agent;

namespace ZabkaPurchaseAnalyzer.Core.Tests.Memory;

/// <summary>
/// Tests for <see cref="SqliteConversationMemoryStore"/> verifying disk persistence
/// and in-session caching behavior.
/// </summary>
public class SqliteConversationMemoryStoreTests : IAsyncLifetime
{
    private readonly string _dbPath;
    private readonly string _connectionString;
    private SqliteConnection _connection = null!;

    public SqliteConversationMemoryStoreTests()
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
            CREATE TABLE IF NOT EXISTS agent_conversation_history (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id TEXT NOT NULL,
                turn_index INTEGER NOT NULL,
                role TEXT NOT NULL,
                content TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_agent_conversation_history_session ON agent_conversation_history(session_id, turn_index);";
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
    public async Task Append_ThenGetHistory_ReturnsEntriesOldestToNewest()
    {
        await using var store = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history");

        await store.AppendAsync("session-1", new MemoryEntry("user", "hello", DateTimeOffset.UtcNow));
        await store.AppendAsync("session-1", new MemoryEntry("assistant", "hi there", DateTimeOffset.UtcNow.AddSeconds(1)));

        var result = await store.GetHistoryAsync("session-1", 10);

        result.Should().HaveCount(2);
        result[0].Role.Should().Be("user");
        result[0].Content.Should().Be("hello");
        result[1].Role.Should().Be("assistant");
        result[1].Content.Should().Be("hi there");
    }

    [Fact]
    public async Task HistoryPersistsAcrossStoreInstances()
    {
        // First store instance: append data.
        await using (var store1 = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history"))
        {
            await store1.AppendAsync("session-1", new MemoryEntry("user", "persist me", DateTimeOffset.UtcNow));
        }

        // Second store instance: should load from disk.
        await using (var store2 = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history"))
        {
            var result = await store2.GetHistoryAsync("session-1", 10);

            result.Should().HaveCount(1);
            result[0].Content.Should().Be("persist me");
        }
    }

    [Fact]
    public async Task GetHistory_LoadsFromDiskOnCacheMiss()
    {
        // Pre-populate disk directly.
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO agent_conversation_history (session_id, turn_index, role, content, created_at)
            VALUES (@sessionId, 0, 'user', 'preloaded', @createdAt)";
        cmd.Parameters.AddWithValue("@sessionId", "session-1");
        cmd.Parameters.AddWithValue("@createdAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();

        await using var store = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history");

        var result = await store.GetHistoryAsync("session-1", 10);

        result.Should().HaveCount(1);
        result[0].Content.Should().Be("preloaded");
    }

    [Fact]
    public async Task GetHistory_RespectsMaxTurns()
    {
        await using var store = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history");

        await store.AppendAsync("session-1", new MemoryEntry("user", "turn 1", DateTimeOffset.UtcNow));
        await store.AppendAsync("session-1", new MemoryEntry("assistant", "reply 1", DateTimeOffset.UtcNow.AddSeconds(1)));
        await store.AppendAsync("session-1", new MemoryEntry("user", "turn 2", DateTimeOffset.UtcNow.AddSeconds(2)));

        var result = await store.GetHistoryAsync("session-1", 2);

        result.Should().HaveCount(2);
        result[0].Content.Should().Be("reply 1");
        result[1].Content.Should().Be("turn 2");
    }

    [Fact]
    public async Task SessionsAreIsolated()
    {
        await using var store = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history");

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
    public async Task Clear_RemovesSessionFromDisk()
    {
        await using (var store1 = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history"))
        {
            await store1.AppendAsync("session-1", new MemoryEntry("user", "to be cleared", DateTimeOffset.UtcNow));
        }

        await using (var store2 = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history"))
        {
            await store2.ClearAsync("session-1");
        }

        await using (var store3 = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history"))
        {
            var result = await store3.GetHistoryAsync("session-1", 10);
            result.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task GetHistory_ReturnsEmpty_WhenNoEntries()
    {
        await using var store = new SqliteConversationMemoryStore(_connectionString, "agent_conversation_history");

        var result = await store.GetHistoryAsync("nonexistent", 10);

        result.Should().BeEmpty();
    }
}