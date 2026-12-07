namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;

public class DbInitializerTests
{
    [Fact]
    public void Initialize_CreateDatabase_WhenDatabaseDoesNotExist_ShouldSucceed()
    {
        // Arrange - tear down any database left behind by a previous run
        var dbPath = PrepareDatabasePath("test-init");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();
        File.Exists(dbPath).Should().BeTrue();
    }

    [Fact]
    public void Initialize_CreateDatabase_WhenDatabaseAlreadyExists_ShouldSucceed()
    {
        // Arrange - tear down any database left behind by a previous run
        var dbPath = PrepareDatabasePath("test-exists");
        var connectionString = $"Data Source={dbPath}";

        // Create empty database file first
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();
    }

    [Fact]
    public void Initialize_CreateTables_WhenInitializingDatabase_ShouldCreateAllTables()
    {
        // Arrange - tear down any database left behind by a previous run
        var dbPath = PrepareDatabasePath("test-tables");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify tables were created
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var tableNames = new[] { "receipts", "line_items", "discounts", "nutrition_records", "scraper_state" };
        foreach (var tableName in tableNames)
        {
            var command = connection.CreateCommand();
            command.CommandText = $"SELECT name FROM sqlite_master WHERE type='table' AND name=@name";
            command.Parameters.AddWithValue("@name", tableName);
            var reader = command.ExecuteReader();
            reader.Read().Should().BeTrue($"Table {tableName} should exist");
        }
    }

    [Fact]
    public void Initialize_CreateIndexes_WhenInitializingDatabase_ShouldCreateIndexes()
    {
        // Arrange - tear down any database left behind by a previous run
        var dbPath = PrepareDatabasePath("test-indexes");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify indexes were created
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='index' AND name IN ('idx_receipts_timestamp', 'idx_line_items_name')";
        var reader = command.ExecuteReader();

        var indexesFound = 0;
        while (reader.Read())
        {
            indexesFound++;
        }

        indexesFound.Should().Be(2, "both indexes should exist");
    }

    [Fact]
    public void Initialize_ScraperState_WhenInitializingDatabase_ShouldInsertDefaultState()
    {
        // Arrange - tear down any database left behind by a previous run
        var dbPath = PrepareDatabasePath("test-state");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        // Verify scraper_state was populated
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM scraper_state WHERE key = 'last_pulled_timestamp'";
        var resultValue = command.ExecuteScalar();

        resultValue.Should().NotBeNull();
        resultValue.ToString().Should().Be("0");
    }

    [Fact]
    public void Initialize_Idempotent_WhenCalledMultipleTimes_ShouldSucceed()
    {
        // Arrange - tear down any database left behind by a previous run
        var dbPath = PrepareDatabasePath("test-idempotent");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result1 = initializer.Initialize(connectionString);
        var result2 = initializer.Initialize(connectionString);

        // Assert
        result1.IsOk.Should().BeTrue();
        result2.IsOk.Should().BeTrue();
    }

    [Fact]
    public void Initialize_InvalidConnectionString_ShouldReturnError()
    {
        // Arrange
        var invalidConnectionString = "Data Source=\\invalid\\path\\with\\invalid\\characters<>.db";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(invalidConnectionString);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error!.Message.Should().Contain("Failed to initialize database");
    }

    /// <summary>
    /// Builds a stable database path in the current directory and removes any database
    /// left behind by a previous test run so the test starts from a clean state.
    /// </summary>
    private static string PrepareDatabasePath(string name)
    {
        var dbPath = Path.Combine(Directory.GetCurrentDirectory(), $"{name}.db");
        TearDownDatabase(dbPath);
        return dbPath;
    }

    /// <summary>
    /// Deletes the database file and its SQLite sidecar files, releasing any pooled
    /// connections first so Windows file locks do not block deletion.
    /// </summary>
    private static void TearDownDatabase(string dbPath)
    {
        SqliteConnection.ClearAllPools();

        foreach (var candidate in new[] { dbPath, $"{dbPath}-journal", $"{dbPath}-wal", $"{dbPath}-shm" })
        {
            if (File.Exists(candidate))
            {
                File.Delete(candidate);
            }
        }
    }
}
