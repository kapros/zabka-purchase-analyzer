namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred during database operations.
/// </summary>
/// <param name="Message">The error message.</param>
/// <param name="InnerError">An optional inner error that caused this error.</param>
public record DatabaseError(
    string Message,
    string? InnerError = null
);
