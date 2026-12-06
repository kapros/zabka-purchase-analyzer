namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred during web scraping.
/// </summary>
/// <param name="Description">A description of the scraping error.</param>
public record ScraperError(
    string Description
);
