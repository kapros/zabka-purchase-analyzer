namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error during data validation.
/// </summary>
/// <param name="Field">The field that failed validation.</param>
/// <param name="Message">A description of the validation error.</param>
public record ValidationError(
    string Field,
    string Message
);

/// <summary>
/// Factory method to create a ValidationError with only a message.
/// </summary>
public static class ValidationErrorFactory
{
    public static ValidationError Create(string message) => new(string.Empty, message);
}
