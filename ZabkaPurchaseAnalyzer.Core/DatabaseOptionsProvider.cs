using Microsoft.Extensions.Configuration;

namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// Provides database connection string configuration from environment variables, config files, and default values.
/// </summary>
public class DatabaseOptionsProvider : IDatabaseOptionsProvider
{
    private const string EnvironmentVariableName = "DB_PATH";
    private const string ConfigSectionName = "Database";
    private const string ConfigKey = "ConnectionString";
    private const string DefaultDatabaseFilename = "zabka.db";

    private readonly DatabaseOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="DatabaseOptionsProvider"/> class.
    /// </summary>
    /// <param name="configuration">The configuration root containing environment variables and appsettings.</param>
    public DatabaseOptionsProvider(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // Try environment variable first
        var environmentPath = configuration[EnvironmentVariableName];
        
        // Then try config file section
        var configSection = configuration.GetSection(ConfigSectionName);
        var configPath = configSection[ConfigKey];

        var connectionString = ResolveConnectionString(environmentPath, configPath);

        _options = new DatabaseOptions
        {
            ConnectionString = connectionString
        };
    }

    /// <inheritdoc/>
    public DatabaseOptions GetOptions() => _options;

    private static string ResolveConnectionString(string? environmentPath, string? configPath)
    {
        // Priority: environment variable > config file > default location

        if (!string.IsNullOrWhiteSpace(environmentPath))
        {
            return GetConnectionString(environmentPath);
        }

        if (!string.IsNullOrWhiteSpace(configPath))
        {
            return GetConnectionString(configPath);
        }

        // Default to database file in current working directory
        var baseDir = Directory.GetCurrentDirectory();
        Directory.CreateDirectory(baseDir); // Ensure directory exists
        var defaultPath = Path.Combine(baseDir, DefaultDatabaseFilename);
        return GetConnectionString(defaultPath);
    }

    private static string GetConnectionString(string filePath)
    {
        // Validate the file path
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Database file path cannot be null or whitespace.", nameof(filePath));
        }

        // Normalize the path
        var fullPath = Path.GetFullPath(filePath);
        
        // Create parent directory if it doesn't exist
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Return the SQLite connection string
        return $"Data Source={fullPath};Version=3;";
    }
}
