namespace ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Represents an error that occurred when a document is a duplicate.
/// </summary>
/// <param name="DocumentNumber">The document number that is duplicated.</param>
/// <param name="StoreId">The store identifier where the duplicate occurred.</param>
public record DuplicateError(
    long DocumentNumber,
    string StoreId
);
