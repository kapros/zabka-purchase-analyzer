namespace ZabkaPurchaseAnalyzer.Core.Parsing;

using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Decodes a Żabka eParagon and extracts its structured receipt data.
/// </summary>
/// <remarks>
/// The eParagon is a JWT envelope whose payload contains the <c>dokument.paragon</c> object.
/// The signature is not verified; the token is treated as a trusted data container.
/// </remarks>
public interface IReceiptParser
{
    /// <summary>
    /// Reads an eParagon JSON file, extracts the <c>data</c> JWT field, decodes its payload,
    /// and extracts the structured receipt.
    /// </summary>
    /// <param name="filePath">The path to the eParagon JSON file.</param>
    /// <returns>The parsed receipt, or a structured parse error.</returns>
    Result<Receipt, ParseError> Parse(string filePath);

    /// <summary>
    /// Decodes the supplied compact JWT and extracts the structured receipt.
    /// </summary>
    /// <param name="jwt">The compact JWT taken from the eParagon <c>data</c> field.</param>
    /// <returns>The parsed receipt, or a structured parse error.</returns>
    Result<Receipt, ParseError> ParseFromJwt(string jwt);
}
