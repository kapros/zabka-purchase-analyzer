namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// Provides database connection string configuration.
/// </summary>
public interface IDatabaseOptionsProvider
{
    /// <summary>
    /// Gets the database options, including the connection string.
    /// </summary>
    /// <returns>The configured <see cref="DatabaseOptions"/>.</returns>
    DatabaseOptions GetOptions();
}
