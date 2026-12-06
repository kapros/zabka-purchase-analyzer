namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error when a record is not found.
/// </summary>
/// <param name="Message">The error message.</param>
public record NotFoundError(string Message);
