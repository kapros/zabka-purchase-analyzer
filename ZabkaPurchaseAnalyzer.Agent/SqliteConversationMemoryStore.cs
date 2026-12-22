using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// SQLite-backed implementation of <see cref="IMemoryStore"/> with an in-session
/// write-through cache. History is persisted to disk and survives restarts.
/// Disk reads occur only on first access of a session; subsequent reads hit the warm cache.
/// </summary>
public sealed class SqliteConversationMemoryStore : IMemoryStore, IAsyncDisposable
{
    private readonly string _connectionString;
    private readonly string _tableName;
    private readonly ConcurrentDictionary<string, List<MemoryEntry>> _cache = new();
    private static readonly object _tableInitLock = new();
    private static readonly HashSet<string> _initializedTables = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteConversationMemoryStore"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite connection string.</param>
    /// <param name="tableName">The database table used for persistence.</param>
    public SqliteConversationMemoryStore(string connectionString, string tableName)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(tableName);

        _connectionString = NormalizeConnectionString(connectionString, ensureDirectory: true);
        _tableName = SanitizeTableName(tableName);
        EnsureTableExists();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MemoryEntry>> GetHistoryAsync(string sessionId, int maxTurns, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        cancellationToken.ThrowIfCancellationRequested();

        // Read-through cache: return from memory when warm.
        if (_cache.TryGetValue(sessionId, out var cached))
        {
            var recent = cached
                .Skip(Math.Max(0, cached.Count - maxTurns))
                .ToList();
            return recent;
        }

        // Cache miss: load from disk, then warm the cache.
        var entries = await LoadFromDiskAsync(sessionId, maxTurns, cancellationToken);
        _cache[sessionId] = entries;
        return entries;
    }

    /// <inheritdoc/>
    public async Task AppendAsync(string sessionId, MemoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        cancellationToken.ThrowIfCancellationRequested();

        // Write-through: update cache first, then persist to disk.
        _cache.AddOrUpdate(
            sessionId,
            _ => new List<MemoryEntry> { entry },
            (_, list) =>
            {
                list.Add(entry);
                return list;
            });

        var turnIndex = GetNextTurnIndex(sessionId);
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = $@"
            INSERT INTO {_tableName} (session_id, turn_index, role, content, created_at)
            VALUES (@sessionId, @turnIndex, @role, @content, @createdAt)";
        command.Parameters.AddWithValue("@sessionId", sessionId);
        command.Parameters.AddWithValue("@turnIndex", turnIndex);
        command.Parameters.AddWithValue("@role", entry.Role);
        command.Parameters.AddWithValue("@content", entry.Content);
        command.Parameters.AddWithValue("@createdAt", entry.Timestamp.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task ClearAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        cancellationToken.ThrowIfCancellationRequested();

        _cache.TryRemove(sessionId, out _);

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM {_tableName} WHERE session_id = @sessionId";
        command.Parameters.AddWithValue("@sessionId", sessionId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
    private async Task<List<MemoryEntry>> LoadFromDiskAsync(string sessionId, int maxTurns, CancellationToken cancellationToken)
    {
        var entries = new List<MemoryEntry>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = $@"
            SELECT role, content, created_at
            FROM {_tableName}
            WHERE session_id = @sessionId
            ORDER BY turn_index DESC
            LIMIT @maxTurns";
        command.Parameters.AddWithValue("@sessionId", sessionId);
        command.Parameters.AddWithValue("@maxTurns", maxTurns);

        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            entries.Add(new MemoryEntry(
                reader.GetString(0),
                reader.GetString(1),
                DateTimeOffset.Parse(reader.GetString(2))));
        }

        entries.Reverse(); // oldest-to-newest
        return entries;
    }

    private int GetNextTurnIndex(string sessionId)
    {
        if (_cache.TryGetValue(sessionId, out var entries))
        {
            return entries.Count;
        }
        return 0;
    }

    private static string NormalizeConnectionString(string connectionString, bool ensureDirectory)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        var fullPath = Path.GetFullPath(builder.DataSource);

        if (ensureDirectory)
        {
            try
            {
                var directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        return $"Data Source={fullPath};Mode=ReadWriteCreate;Cache=Shared";
    }

    private static string SanitizeTableName(string tableName)
    {
        foreach (var c in tableName)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                throw new ArgumentException(
                    $"Invalid table name '{tableName}'. Only alphanumeric characters and underscore are allowed.",
                    nameof(tableName));
            }
        }
        return tableName;
    }

    private void EnsureTableExists()
    {
        lock (_tableInitLock)
        {
            if (_initializedTables.Contains(_tableName))
            {
                return;
            }

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $@"
                CREATE TABLE IF NOT EXISTS {_tableName} (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    session_id TEXT NOT NULL,
                    turn_index INTEGER NOT NULL,
                    role TEXT NOT NULL,
                    content TEXT NOT NULL,
                    created_at TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_{_tableName}_session ON {_tableName}(session_id, turn_index);
            ";
            command.ExecuteNonQuery();
            _initializedTables.Add(_tableName);
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}