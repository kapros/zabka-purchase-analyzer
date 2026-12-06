namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// Options for configuring the database connection.
/// </summary>
public class DatabaseOptions
{
    /// <summary>
    /// Gets or sets the SQLite database connection string.
    /// Defaults to a "zabka.db" file in the application's base directory.
    /// </summary>
    public required string ConnectionString { get; set; }
}
