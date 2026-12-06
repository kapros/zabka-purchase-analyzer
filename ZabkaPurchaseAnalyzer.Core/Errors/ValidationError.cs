namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred during data validation.
/// </summary>
/// <param name="Field">The field that failed validation.</param>
/// <param name="Message">A description of the validation error.</param>
public record ValidationError(
    string Field,
    string Message
);
