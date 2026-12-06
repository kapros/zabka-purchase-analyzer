namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred while parsing a file.
/// </summary>
/// <param name="FilePath">The path of the file that failed to parse.</param>
/// <param name="Description">A description of the parsing error.</param>
public record ParseError(
    string FilePath,
    string Description
);
