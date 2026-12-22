using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// SQLite-backed implementation of <see cref="IFactMemoryStore"/> with an in-session
/// write-through cache. Facts are persisted to disk and survive restarts.
/// Disk reads occur only on first access of a session; subsequent reads hit the warm cache.
/// </summary>
public sealed class SqliteFactMemoryStore : IFactMemoryStore, IAsyncDisposable
{
    private readonly string _connectionString;
    private readonly string _tableName;
    private readonly ConcurrentDictionary<string, Dictionary<string, FactEntry>> _cache = new();
    private static readonly object _tableInitLock = new();
    private static readonly HashSet<string> _initializedTables = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteFactMemoryStore"/> class.
    /// </summary>
    /// <param name="connectionString">The SQLite connection string.</param>
    /// <param name="tableName">The database table used for persistence.</param>
    public SqliteFactMemoryStore(string connectionString, string tableName)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(tableName);

        _connectionString = NormalizeConnectionString(connectionString, ensureDirectory: true);
        _tableName = SanitizeTableName(tableName);
        EnsureTableExists();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FactEntry>> GetFactsAsync(string sessionId, int maxFacts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        cancellationToken.ThrowIfCancellationRequested();

        // Read-through cache: return from memory when warm.
        if (_cache.TryGetValue(sessionId, out var cached))
        {
            var result = cached
                .Values
                .OrderByDescending(f => f.UpdatedAt)
                .Take(maxFacts)
                .ToList();
            return result;
        }

        // Cache miss: load from disk, then warm the cache.
        var facts = await LoadFromDiskAsync(sessionId, maxFacts, cancellationToken);
        _cache[sessionId] = facts.ToDictionary(f => f.FactKey);
        return facts;
    }

    /// <inheritdoc/>
    public async Task UpsertFactAsync(string sessionId, FactEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        cancellationToken.ThrowIfCancellationRequested();

        // Write-through: update cache first, then persist to disk.
        _cache.AddOrUpdate(
            sessionId,
            _ => new Dictionary<string, FactEntry> { [entry.FactKey] = entry },
            (_, dict) =>
            {
                dict[entry.FactKey] = entry;
                return dict;
            });

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = $@"
            INSERT INTO {_tableName} (session_id, fact_key, fact_value, confidence, source_turn, updated_at)
            VALUES (@sessionId, @factKey, @factValue, @confidence, @sourceTurn, @updatedAt)
            ON CONFLICT(session_id, fact_key) DO UPDATE SET
                fact_value = @factValue,
                confidence = @confidence,
                source_turn = @sourceTurn,
                updated_at = @updatedAt";
        command.Parameters.AddWithValue("@sessionId", sessionId);
        command.Parameters.AddWithValue("@factKey", entry.FactKey);
        command.Parameters.AddWithValue("@factValue", entry.FactValue);
        command.Parameters.AddWithValue("@confidence", entry.Confidence);
        command.Parameters.AddWithValue("@sourceTurn", entry.SourceTurn);
        command.Parameters.AddWithValue("@updatedAt", entry.UpdatedAt.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task RemoveFactAsync(string sessionId, string factKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        cancellationToken.ThrowIfCancellationRequested();

        if (_cache.TryGetValue(sessionId, out var facts))
        {
            facts.Remove(factKey);
        }

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM {_tableName} WHERE session_id = @sessionId AND fact_key = @factKey";
        command.Parameters.AddWithValue("@sessionId", sessionId);
        command.Parameters.AddWithValue("@factKey", factKey);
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

    private async Task<List<FactEntry>> LoadFromDiskAsync(string sessionId, int maxFacts, CancellationToken cancellationToken)
    {
        var facts = new List<FactEntry>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = $@"
            SELECT fact_key, fact_value, confidence, source_turn, updated_at
            FROM {_tableName}
            WHERE session_id = @sessionId
            ORDER BY updated_at DESC
            LIMIT @maxFacts";
        command.Parameters.AddWithValue("@sessionId", sessionId);
        command.Parameters.AddWithValue("@maxFacts", maxFacts);

        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            facts.Add(new FactEntry(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetDouble(2),
                reader.GetInt32(3),
                DateTimeOffset.Parse(reader.GetString(4))));
        }

        return facts;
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
                    session_id TEXT NOT NULL,
                    fact_key TEXT NOT NULL,
                    fact_value TEXT NOT NULL,
                    confidence REAL NOT NULL DEFAULT 1.0,
                    source_turn INTEGER NOT NULL,
                    updated_at TEXT NOT NULL,
                    PRIMARY KEY (session_id, fact_key)
                );
                CREATE INDEX IF NOT EXISTS idx_{_tableName}_session ON {_tableName}(session_id);
            ";
            command.ExecuteNonQuery();
            _initializedTables.Add(_tableName);
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}