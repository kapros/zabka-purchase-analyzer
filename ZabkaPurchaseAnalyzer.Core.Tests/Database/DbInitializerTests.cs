namespace ZabkaPurchaseAnalyzer.Core.Tests.Database;

using System.Threading;
using Microsoft.Data.Sqlite;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Errors;
using FluentAssertions;

public class DbInitializerTests
{
    [Fact]
    public void Initialize_CreateDatabase_WhenDatabaseDoesNotExist_ShouldSucceed()
    {
        // Arrange
        var dbPath = Path.Combine(Path.GetTempPath(), $"test-init-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();
        File.Exists(dbPath).Should().BeTrue();

        // Cleanup - SQLite might hold locks briefly after close, so wait a bit
        Thread.Sleep(500);
        File.Delete(dbPath);
    }

    [Fact]
    public void Initialize_CreateDatabase_WhenDatabaseAlreadyExists_ShouldSucceed()
    {
        // Arrange
        var dbPath = Path.Combine(Path.GetTempPath(), $"test-exists-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";

        // Create empty database file first
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var initializer = new DbInitializer();

        // Act
        var result = initializer.Initialize(connectionString);

        // Assert
        result.IsOk.Should().BeTrue();

        // Cleanup
        File.Delete(dbPath);
    }

    [Fact]
    public void Initialize_CreateTables_WhenInitializingDatabase_ShouldCreateAllTables()
    {
        // Arrange
        var dbPath = Path.Combine(Path.GetTempPath(), $"test-tables-{Guid.NewGuid()}.db");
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

        // Cleanup
        File.Delete(dbPath);
    }

    [Fact]
    public void Initialize_CreateIndexes_WhenInitializingDatabase_ShouldCreateIndexes()
    {
        // Arrange
        var dbPath = Path.Combine(Path.GetTempPath(), $"test-indexes-{Guid.NewGuid()}.db");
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

        // Cleanup
        File.Delete(dbPath);
    }

    [Fact]
    public void Initialize_ScraperState_WhenInitializingDatabase_ShouldInsertDefaultState()
    {
        // Arrange
        var dbPath = Path.Combine(Path.GetTempPath(), $"test-state-{Guid.NewGuid()}.db");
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

        // Cleanup
        File.Delete(dbPath);
    }

    [Fact]
    public void Initialize_Idempotent_WhenCalledMultipleTimes_ShouldSucceed()
    {
        // Arrange
        var dbPath = Path.Combine(Path.GetTempPath(), $"test-idempotent-{Guid.NewGuid()}.db");
        var connectionString = $"Data Source={dbPath}";
        var initializer = new DbInitializer();

        // Act
        var result1 = initializer.Initialize(connectionString);
        var result2 = initializer.Initialize(connectionString);

        // Assert
        result1.IsOk.Should().BeTrue();
        result2.IsOk.Should().BeTrue();

        // Cleanup - SQLite might hold locks briefly after close, so wait a bit
        Thread.Sleep(500);
        File.Delete(dbPath);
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
}
