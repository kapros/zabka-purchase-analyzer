namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// A discriminated union type for representing operations that can either succeed with a value or fail with an error.
/// </summary>
/// <typeparam name="TOk">The type of the success value.</typeparam>
/// <typeparam name="TErr">The type of the error value.</typeparam>
/// <remarks>
/// This struct provides a functional approach to error handling, avoiding exceptions for expected failure cases.
/// Use the <see cref="Success(TOk)"/> and <see cref="Fail(TErr)"/> static methods to create instances.
/// </remarks>
public readonly record struct Result<TOk, TErr>
{
    /// <summary>
    /// Gets the success value if the result is OK, or null if the result is a failure.
    /// </summary>
    public readonly TOk? Ok { get; } = default;

    /// <summary>
    /// Gets the error value if the result is a failure, or null if the result is OK.
    /// </summary>
    public readonly TErr? Error { get; } = default;

    /// <summary>
    /// Gets a value indicating whether the result is OK (success).
    /// </summary>
    public bool IsOk => Error is null;

    /// <summary>
    /// Initializes a new Result instance with a success value.
    /// </summary>
    /// <param name="ok">The success value.</param>
    private Result(TOk ok) => Ok = ok;

    /// <summary>
    /// Initializes a new Result instance with an error value.
    /// </summary>
    /// <param name="error">The error value.</param>
    private Result(TErr error) => Error = error;

    /// <summary>
    /// Creates a success Result with the specified value.
    /// </summary>
    /// <param name="value">The success value.</param>
    /// <returns>A Result representing a successful operation.</returns>
    public static Result<TOk, TErr> Success(TOk value) => new(value);

    /// <summary>
    /// Creates a failure Result with the specified error.
    /// </summary>
    /// <param name="error">The error value.</param>
    /// <returns>A Result representing a failed operation.</returns>
    public static Result<TOk, TErr> Fail(TErr error) => new(error);
}
