namespace ZabkaPurchaseAnalyzer.Core.Parsing;

using System.Globalization;
using System.Text;
using System.Text.Json;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Default <see cref="IReceiptParser"/> implementation.
/// </summary>
/// <remarks>
/// The eParagon JWT is decoded without verifying its signature. The payload is expected to contain
/// a <c>dokument.paragon</c> object holding the receipt header, <c>towar</c> (line item) entries and
/// <c>rabat</c> (discount) entries. All monetary values are treated as integers in grosz.
/// </remarks>
public sealed class ReceiptParser : IReceiptParser
{
    private const string EmptyPath = "";
    private const string MissingPrefix = "Missing or invalid required field ";

    /// <inheritdoc/>
    public Result<Receipt, ParseError> Parse(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Fail(EmptyPath, "File path must not be empty.");
        }

        string content;
        try
        {
            if (!File.Exists(filePath))
            {
                return Fail(filePath, "File not found.");
            }

            content = File.ReadAllText(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(filePath, $"Failed to read file: {ex.Message}");
        }

        string jwt;
        try
        {
            using var fileDocument = JsonDocument.Parse(content);
            if (!fileDocument.RootElement.TryGetProperty("data", out var dataElement) ||
                dataElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrEmpty(dataElement.GetString()))
            {
                return Fail(filePath, "Missing required 'data' field containing the eParagon JWT.");
            }

            jwt = dataElement.GetString()!;
        }
        catch (JsonException ex)
        {
            return Fail(filePath, $"File is not valid JSON: {ex.Message}");
        }

        return ParseJwt(jwt, filePath);
    }

    /// <inheritdoc/>
    public Result<Receipt, ParseError> ParseFromJwt(string jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt))
        {
            return Fail(EmptyPath, "JWT must not be empty.");
        }

        return ParseJwt(jwt, EmptyPath);
    }

    private static Result<Receipt, ParseError> ParseJwt(string jwt, string filePath)
    {
        var segments = jwt.Split('.');
        if (segments.Length != 3)
        {
            return Fail(filePath, "Malformed JWT: expected three dot-separated segments.");
        }

        string payloadJson;
        try
        {
            payloadJson = DecodeBase64Url(segments[1]);
        }
        catch (FormatException ex)
        {
            return Fail(filePath, $"Malformed JWT payload encoding: {ex.Message}");
        }

        JsonDocument payloadDocument;
        try
        {
            payloadDocument = JsonDocument.Parse(payloadJson);
        }
        catch (JsonException ex)
        {
            return Fail(filePath, $"JWT payload is not valid JSON: {ex.Message}");
        }

        using (payloadDocument)
        {
            if (!payloadDocument.RootElement.TryGetProperty("dokument", out var dokumentElement) ||
                dokumentElement.ValueKind != JsonValueKind.Object ||
                !dokumentElement.TryGetProperty("paragon", out var paragon) ||
                paragon.ValueKind != JsonValueKind.Object)
            {
                return Fail(filePath, "Missing required 'dokument.paragon' object in JWT payload.");
            }

            return ExtractReceipt(paragon, filePath);
        }
    }

    private static Result<Receipt, ParseError> ExtractReceipt(JsonElement paragon, string filePath)
    {
        if (!TryGetInt64(paragon, "nrDok", out var documentNumber))
        {
            return Fail(filePath, MissingField("dokument.paragon.nrDok"));
        }

        if (!TryGetString(paragon, "nrKasy", out var storeId))
        {
            return Fail(filePath, MissingField("dokument.paragon.nrKasy"));
        }

        if (!TryGetString(paragon, "zakSprzed", out var saleTimestampText) ||
            !DateTimeOffset.TryParse(saleTimestampText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var saleTimestamp))
        {
            return Fail(filePath, MissingField("dokument.paragon.zakSprzed"));
        }

        if (!paragon.TryGetProperty("podsum", out var podsum) ||
            podsum.ValueKind != JsonValueKind.Object ||
            !TryGetInt32(podsum, "sumaBrutto", out var totalGrosz))
        {
            return Fail(filePath, MissingField("dokument.paragon.podsum.sumaBrutto"));
        }

        var lineItems = new List<LineItem>();
        var discounts = new List<Discount>();

        if (paragon.TryGetProperty("pozycja", out var pozycja) && pozycja.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in pozycja.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (entry.TryGetProperty("towar", out var towar) && towar.ValueKind == JsonValueKind.Object)
                {
                    var lineItemResult = ExtractLineItem(towar, filePath);
                    if (!lineItemResult.IsOk)
                    {
                        return Result<Receipt, ParseError>.Fail(lineItemResult.Error!);
                    }

                    lineItems.Add(lineItemResult.Ok!);
                }
                else if (entry.TryGetProperty("rabat", out var rabat) && rabat.ValueKind == JsonValueKind.Object)
                {
                    var discountResult = ExtractDiscount(rabat, lineItems, filePath);
                    if (!discountResult.IsOk)
                    {
                        return Result<Receipt, ParseError>.Fail(discountResult.Error!);
                    }

                    discounts.Add(discountResult.Ok!);
                }
            }
        }

        var receipt = new Receipt(
            DocumentNumber: documentNumber,
            StoreId: storeId,
            SaleTimestamp: saleTimestamp,
            TotalGrosz: totalGrosz,
            LineItems: lineItems,
            Discounts: discounts
        );

        return Result<Receipt, ParseError>.Success(receipt);
    }

    private static Result<LineItem, ParseError> ExtractLineItem(JsonElement towar, string filePath)
    {
        if (!TryGetString(towar, "nazwa", out var name) ||
            !TryGetDecimal(towar, "ilosc", out var quantity) ||
            !TryGetInt32(towar, "cena", out var unitPriceGrosz) ||
            !TryGetInt32(towar, "brutto", out var grossTotalGrosz) ||
            !TryGetString(towar, "jm", out var unitOfMeasure) ||
            !TryGetString(towar, "idStPTU", out var vatRateId))
        {
            return Result<LineItem, ParseError>.Fail(new ParseError(filePath, "Missing or invalid required field in 'towar' entry."));
        }

        return Result<LineItem, ParseError>.Success(new LineItem(
            Name: name,
            Quantity: quantity,
            UnitPriceGrosz: unitPriceGrosz,
            GrossTotalGrosz: grossTotalGrosz,
            UnitOfMeasure: unitOfMeasure,
            VatRateId: vatRateId
        ));
    }

    private static Result<Discount, ParseError> ExtractDiscount(JsonElement rabat, IReadOnlyList<LineItem> precedingItems, string filePath)
    {
        if (!TryGetInt32(rabat, "wart", out var amountGrosz))
        {
            return Result<Discount, ParseError>.Fail(new ParseError(filePath, "Missing or invalid required field 'wart' in 'rabat' entry."));
        }

        // Associate the discount with the preceding line item; fall back to the discount's own name.
        var productName = precedingItems.Count > 0
            ? precedingItems[^1].Name
            : TryGetString(rabat, "nazwa", out var rabatName) ? rabatName : string.Empty;

        return Result<Discount, ParseError>.Success(new Discount(ProductName: productName, AmountGrosz: amountGrosz));
    }

    private static bool TryGetString(JsonElement parent, string propertyName, out string value)
    {
        value = string.Empty;
        if (parent.TryGetProperty(propertyName, out var element) && element.ValueKind == JsonValueKind.String)
        {
            var raw = element.GetString();
            if (!string.IsNullOrEmpty(raw))
            {
                value = raw;
                return true;
            }
        }

        return false;
    }

    private static bool TryGetInt32(JsonElement parent, string propertyName, out int value)
    {
        value = 0;
        if (!parent.TryGetProperty(propertyName, out var element))
        {
            return false;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt32(out value),
            JsonValueKind.String => int.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }

    private static bool TryGetInt64(JsonElement parent, string propertyName, out long value)
    {
        value = 0;
        if (!parent.TryGetProperty(propertyName, out var element))
        {
            return false;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt64(out value),
            JsonValueKind.String => long.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }

    private static bool TryGetDecimal(JsonElement parent, string propertyName, out decimal value)
    {
        value = 0m;
        if (!parent.TryGetProperty(propertyName, out var element))
        {
            return false;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDecimal(out value),
            JsonValueKind.String => decimal.TryParse(element.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }

    private static string DecodeBase64Url(string input)
    {
        var normalized = input.Replace('-', '+').Replace('_', '/');
        normalized = (normalized.Length % 4) switch
        {
            2 => normalized + "==",
            3 => normalized + "=",
            _ => normalized
        };

        var bytes = Convert.FromBase64String(normalized);
        return Encoding.UTF8.GetString(bytes);
    }

    private static string MissingField(string fieldPath) => $"{MissingPrefix}'{fieldPath}'.";

    private static Result<Receipt, ParseError> Fail(string filePath, string description) =>
        Result<Receipt, ParseError>.Fail(new ParseError(filePath, description));
}
