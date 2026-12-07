namespace ZabkaPurchaseAnalyzer.Core.Tests.Parsing;

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;
using ZabkaPurchaseAnalyzer.Core.Parsing;
using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;

/// <summary>
/// Unit tests for <see cref="ReceiptParser"/> covering Requirements 2.1 - 2.6.
/// </summary>
public class ReceiptParserTests : IDisposable
{
    private static readonly string[] SampleProductNames =
    {
        "Żabka Chleb",
        "Mleko 2%",
        "Kawa \"Ziarnista\"",
        "Batonik Mleczny",
        "Woda Mineralna \\ 0.5L",
        "Ser Żółty",
        "Bułka Kajzerka",
        "Sok Pomarańczowy",
        "Masło Extra",
        "Jogurt Naturalny",
    };

    private static readonly string[] SampleUnitsOfMeasure = { "szt.", "szt", "kg", "l" };

    /// <summary>
    /// Real eParagon JWT payload (JPK_KASA_PARAGON_v2-0) captured from the sample receipt.
    /// </summary>
    private const string SamplePayload =
        """{"dokument":{"naglowek":{"wersja":"JPK_KASA_PARAGON_v2-0","dataJPK":"2026-12-06T11:02:21.000Z"},"podmiot1":{"NIP":"5242824227","nazwaPod":"ALBI KAMIL HERNIK","adresPod":{"kodPoczt":"01-106","miejsc":"WARSZAWA","ulica":"UL. REDUTOWA 25 LOK.U-2"},"nrUnik":"EAO2001620192","nrFabr":"PO109083450","nrEwid":"2022/000092197"},"paragon":{"JPKID":557291,"pamiecChr":1,"nrDok":555563,"pozycja":[{"towar":{"brutto":1399,"cena":1399,"idStPTU":"B","ilosc":"1","jm":"szt.","nazwa":"BAGIETKA CHICKEN BIT NA -B","oper":false}},{"rabat":{"nazwa":"BAGIETKA CHICKEN BIT NA-B","oper":false,"opis":"1","wart":-700,"wartWgPTU":[{"idStPTU":"B","wartStPTU":-700}]}},{"towar":{"brutto":1399,"cena":1399,"idStPTU":"B","ilosc":"1","jm":"szt.","nazwa":"BAGIETK BEKON 250g-B","oper":false}},{"rabat":{"nazwa":"BAGIETK BEKON 250g-B","oper":false,"opis":"1","wart":-700,"wartWgPTU":[{"idStPTU":"B","wartStPTU":-700}]}},{"towar":{"brutto":1399,"cena":1399,"idStPTU":"B","ilosc":"1","jm":"szt.","nazwa":"BAGIETKA GOLDE STRIPS NA-B","oper":false}},{"rabat":{"nazwa":"BAGIETKA GOLDE STRIPS N-B","oper":false,"opis":"1","wart":-700,"wartWgPTU":[{"idStPTU":"B","wartStPTU":-700}]}},{"towar":{"brutto":1900,"cena":950,"idStPTU":"B","ilosc":"2","jm":"szt.","nazwa":"TOST KURCZ I BEKONEM 166g-B","oper":false}},{"rabat":{"nazwa":"TOST KURCZ I BEKONEM 16-B","oper":false,"opis":"1","wart":-475,"wartWgPTU":[{"idStPTU":"B","wartStPTU":-475}]}},{"rabat":{"nazwa":"TOST KURCZ I BEKONEM 16-B","oper":false,"opis":"1","wart":-475,"wartWgPTU":[{"idStPTU":"B","wartStPTU":-475}]}}],"stPTU":[{"id":"A","wart":2300},{"id":"B","wart":800},{"id":"C","wart":500},{"id":"D","wart":0},{"id":"E","wart":"ZW"}],"podsum":{"waluta":"PLN","sumaBrutto":3047,"sumaPod":226,"sumaOpust":-3050,"sumaNetto":[{"idStPTU":"B","brutto":3047,"vat":226}]},"total":{"zaplZwrot":3047},"platnosc":[{"reszta":false,"forma":"10","wart":3047,"nazwa":"Karta kred."}],"zakSprzed":"2026-12-06T11:02:21.000Z","nrKasy":"z7131-1","kasjer":"kasjer_2","nrParag":75,"grafika":1}}}""";

    private readonly List<string> _tempFiles = new();
    private readonly ReceiptParser _parser = new();

    ~ReceiptParserTests() => Dispose();

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
                // Best-effort cleanup; the OS will reclaim leftover temp files.
            }
        }

        _tempFiles.Clear();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Parse_WithValidSampleFile_ShouldExtractReceiptHeader()
    {
        // Arrange
        var filePath = WriteReceiptFile(BuildJwt(SamplePayload));

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeTrue($"parse should succeed, but got: {result.Error?.Description}");
        var receipt = result.Ok!;
        receipt.DocumentNumber.Should().Be(555563);
        receipt.StoreId.Should().Be("z7131-1");
        receipt.SaleTimestamp.Should().Be(new DateTimeOffset(2026, 12, 6, 11, 2, 21, TimeSpan.Zero));
        receipt.TotalGrosz.Should().Be(3047);
    }

    [Fact]
    public void Parse_WithValidSampleFile_ShouldExtractLineItems()
    {
        // Arrange
        var filePath = WriteReceiptFile(BuildJwt(SamplePayload));

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeTrue();
        var items = result.Ok!.LineItems;
        items.Should().HaveCount(4);

        items[0].Should().Be(new LineItem("BAGIETKA CHICKEN BIT NA -B", 1m, 1399, 1399, "szt.", "B"));
        items[1].Should().Be(new LineItem("BAGIETK BEKON 250g-B", 1m, 1399, 1399, "szt.", "B"));
        items[2].Should().Be(new LineItem("BAGIETKA GOLDE STRIPS NA-B", 1m, 1399, 1399, "szt.", "B"));
        items[3].Should().Be(new LineItem("TOST KURCZ I BEKONEM 166g-B", 2m, 950, 1900, "szt.", "B"));
    }

    [Fact]
    public void Parse_WithValidSampleFile_ShouldAssociateDiscountsWithPrecedingLineItem()
    {
        // Arrange
        var filePath = WriteReceiptFile(BuildJwt(SamplePayload));

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeTrue();
        var discounts = result.Ok!.Discounts;
        discounts.Should().HaveCount(5);

        // Each discount is associated with the preceding 'towar' name.
        discounts[0].Should().Be(new Discount("BAGIETKA CHICKEN BIT NA -B", -700));
        discounts[1].Should().Be(new Discount("BAGIETK BEKON 250g-B", -700));
        discounts[2].Should().Be(new Discount("BAGIETKA GOLDE STRIPS NA-B", -700));

        // Two consecutive discounts both link to the same preceding line item.
        discounts[3].Should().Be(new Discount("TOST KURCZ I BEKONEM 166g-B", -475));
        discounts[4].Should().Be(new Discount("TOST KURCZ I BEKONEM 166g-B", -475));

        discounts.Sum(d => d.AmountGrosz).Should().Be(-3050, "the discount sum should match podsum.sumaOpust");
    }

    [Fact]
    public void Parse_WithValidSampleFile_ShouldPreserveGroszAsIntegers()
    {
        // Arrange
        var filePath = WriteReceiptFile(BuildJwt(SamplePayload));

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeTrue();
        var receipt = result.Ok!;
        receipt.TotalGrosz.Should().Be(3047);
        foreach (var item in receipt.LineItems)
        {
            item.UnitPriceGrosz.Should().BeGreaterThan(0);
            item.GrossTotalGrosz.Should().BeGreaterThan(0);
        }

        foreach (var discount in receipt.Discounts)
        {
            discount.AmountGrosz.Should().BeLessThan(0);
        }
    }

    [Fact]
    public void ParseFromJwt_WithValidJwt_ShouldReturnReceipt()
    {
        // Arrange
        var jwt = BuildJwt(SamplePayload);

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.DocumentNumber.Should().Be(555563);
        result.Ok!.LineItems.Should().HaveCount(4);
        result.Ok!.Discounts.Should().HaveCount(5);
    }

    [Fact]
    public void Parse_WithNonExistentFile_ShouldReturnParseError()
    {
        // Arrange
        var filePath = Path.Combine(Directory.GetCurrentDirectory(), $"missing-{Guid.NewGuid()}.json");

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.FilePath.Should().Be(filePath);
        result.Error!.Description.Should().Contain("File not found");
    }

    [Fact]
    public void Parse_WithEmptyFilePath_ShouldReturnParseError()
    {
        // Act
        var result = _parser.Parse(string.Empty);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
    }

    [Fact]
    public void Parse_WithInvalidJsonFile_ShouldReturnParseError()
    {
        // Arrange
        var filePath = WriteTempFile("{ not valid json");

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("not valid JSON");
    }

    [Fact]
    public void Parse_WithMissingDataField_ShouldReturnParseError()
    {
        // Arrange
        var filePath = WriteTempFile("""{"protoVersion":"000"}""");

        // Act
        var result = _parser.Parse(filePath);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("'data'");
    }

    [Fact]
    public void ParseFromJwt_WithMalformedJwt_ShouldReturnParseError()
    {
        // Act
        var result = _parser.ParseFromJwt("not-a-valid-jwt");

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("Malformed JWT");
    }

    [Fact]
    public void ParseFromJwt_WithEmptyJwt_ShouldReturnParseError()
    {
        // Act
        var result = _parser.ParseFromJwt(string.Empty);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
    }

    [Fact]
    public void ParseFromJwt_WithInvalidBase64Payload_ShouldReturnParseError()
    {
        // Act
        var result = _parser.ParseFromJwt("eyJhbGciOiJSUzI1NiJ9.@@@invalid@@@.signature");

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("Malformed JWT payload encoding");
    }

    [Fact]
    public void ParseFromJwt_WithNonJsonPayload_ShouldReturnParseError()
    {
        // Arrange
        var jwt = BuildJwt("this is not json");

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("not valid JSON");
    }

    [Fact]
    public void ParseFromJwt_WithMissingParagon_ShouldReturnParseError()
    {
        // Arrange
        var jwt = BuildJwt("""{"dokument":{"naglowek":{}}}""");

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("dokument.paragon");
    }

    [Fact]
    public void ParseFromJwt_WithMissingRequiredHeaderField_ShouldReturnParseError()
    {
        // Arrange - 'nrDok' is absent from the paragon object.
        var jwt = BuildJwt(
            """{"dokument":{"paragon":{"nrKasy":"z7131-1","zakSprzed":"2026-12-06T11:02:21.000Z","podsum":{"sumaBrutto":100},"pozycja":[]}}}""");

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("nrDok");
    }

    [Fact]
    public void ParseFromJwt_WithMissingPodsum_ShouldReturnParseError()
    {
        // Arrange - 'podsum.sumaBrutto' is absent.
        var jwt = BuildJwt(
            """{"dokument":{"paragon":{"nrDok":1,"nrKasy":"z7131-1","zakSprzed":"2026-12-06T11:02:21.000Z","pozycja":[]}}}""");

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("sumaBrutto");
    }

    [Fact]
    public void ParseFromJwt_WithMissingRequiredTowarField_ShouldReturnParseError()
    {
        // Arrange - the 'towar' entry is missing 'jm'.
        var jwt = BuildJwt(
            """{"dokument":{"paragon":{"nrDok":1,"nrKasy":"z7131-1","zakSprzed":"2026-12-06T11:02:21.000Z","podsum":{"sumaBrutto":100},"pozycja":[{"towar":{"nazwa":"Chleb","ilosc":"1","cena":100,"brutto":100,"idStPTU":"B"}}]}}}""");

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeFalse();
        result.Error.Should().BeOfType<ParseError>();
        result.Error!.Description.Should().Contain("towar");
    }

    [Fact]
    public void ParseFromJwt_WithReceiptWithoutPozycja_ShouldReturnEmptyCollections()
    {
        // Arrange - 'pozycja' is optional.
        var jwt = BuildJwt(
            """{"dokument":{"paragon":{"nrDok":1,"nrKasy":"z7131-1","zakSprzed":"2026-12-06T11:02:21.000Z","podsum":{"sumaBrutto":100}}}}""");

        // Act
        var result = _parser.ParseFromJwt(jwt);

        // Assert
        result.IsOk.Should().BeTrue();
        result.Ok!.LineItems.Should().BeEmpty();
        result.Ok!.Discounts.Should().BeEmpty();
    }

    [Fact]
    public void Property3_JwtPayload_ShouldRoundTripToEquivalentReceipt()
    {
        var property = Prop.ForAll<int, int>((seed, _) =>
        {
            var generated = GenerateReceipt(seed);
            var result = _parser.ParseFromJwt(BuildJwt(generated.PayloadJson));
            if (!result.IsOk)
            {
                return false;
            }

            return ReceiptsEquivalent(generated.Expected, result.Ok!);
        });

        property.QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Property4_DiscountSum_ShouldEqualSumaOpustForArbitraryReceipts()
    {
        var property = Prop.ForAll<int, int>((seed, _) =>
        {
            var generated = GenerateReceipt(seed);
            var result = _parser.ParseFromJwt(BuildJwt(generated.PayloadJson));
            if (!result.IsOk)
            {
                return false;
            }

            return result.Ok!.Discounts.Sum(d => d.AmountGrosz) == generated.SumaOpust;
        });

        property.QuickCheckThrowOnFailure();
    }

    [Fact]
    public void Property5_MonetaryValues_ShouldRemainIntegersForArbitraryReceipts()
    {
        var property = Prop.ForAll<int, int>((seed, _) =>
        {
            var generated = GenerateReceipt(seed);
            var result = _parser.ParseFromJwt(BuildJwt(generated.PayloadJson));
            if (!result.IsOk)
            {
                return false;
            }

            var parsed = result.Ok!;

            var totalMatches = parsed.TotalGrosz == generated.Expected.TotalGrosz;

            var itemPricesMatch = parsed.LineItems
                .Select(item => (item.UnitPriceGrosz, item.GrossTotalGrosz))
                .SequenceEqual(generated.Expected.LineItems.Select(item => (item.UnitPriceGrosz, item.GrossTotalGrosz)));

            var discountAmountsMatch = parsed.Discounts
                .Select(discount => discount.AmountGrosz)
                .SequenceEqual(generated.Expected.Discounts.Select(discount => discount.AmountGrosz));

            return totalMatches && itemPricesMatch && discountAmountsMatch;
        });

        property.QuickCheckThrowOnFailure();
    }

    private static bool ReceiptsEquivalent(Receipt left, Receipt right) =>
        left.DocumentNumber == right.DocumentNumber &&
        left.StoreId == right.StoreId &&
        left.SaleTimestamp == right.SaleTimestamp &&
        left.TotalGrosz == right.TotalGrosz &&
        left.LineItems.SequenceEqual(right.LineItems) &&
        left.Discounts.SequenceEqual(right.Discounts);

    /// <summary>
    /// Builds a random eParagon payload together with the receipt the parser is expected to produce.
    /// Discounts are always placed immediately after the line item they apply to so the parser's
    /// preceding-line-item association is deterministic.
    /// </summary>
    private static GeneratedReceipt GenerateReceipt(int seed)
    {
        var random = new Random(seed);
        var documentNumber = random.NextInt64(1, 1_000_000_000);
        var storeId = $"z{random.Next(1000, 10000)}-{random.Next(1, 10)}";
        var saleTimestamp = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero)
            .ToOffset(TimeSpan.FromHours(random.Next(-12, 15)))
            .AddDays(random.Next(0, 3650))
            .AddSeconds(random.Next(0, 86400));
        var totalGrosz = random.Next(0, 1_000_000);

        var pozycja = new JsonArray();
        var lineItems = new List<LineItem>();
        var discounts = new List<Discount>();

        var itemCount = random.Next(0, 5);
        for (var i = 0; i < itemCount; i++)
        {
            var name = SampleProductNames[random.Next(SampleProductNames.Length)];
            var quantity = (decimal)random.Next(1, 100) / 2;
            var unitPriceGrosz = random.Next(0, 100_000);
            var grossTotalGrosz = random.Next(0, 100_000);
            var unitOfMeasure = SampleUnitsOfMeasure[random.Next(SampleUnitsOfMeasure.Length)];
            var vatRateId = "ABCDE"[random.Next(5)].ToString();

            lineItems.Add(new LineItem(name, quantity, unitPriceGrosz, grossTotalGrosz, unitOfMeasure, vatRateId));

            pozycja.Add(new JsonObject
            {
                ["towar"] = new JsonObject
                {
                    ["nazwa"] = name,
                    ["ilosc"] = quantity,
                    ["cena"] = unitPriceGrosz,
                    ["brutto"] = grossTotalGrosz,
                    ["jm"] = unitOfMeasure,
                    ["idStPTU"] = vatRateId,
                }
            });

            var discountCount = random.Next(0, 3);
            for (var j = 0; j < discountCount; j++)
            {
                var amountGrosz = -random.Next(0, 10_000);
                discounts.Add(new Discount(name, amountGrosz));

                pozycja.Add(new JsonObject
                {
                    ["rabat"] = new JsonObject
                    {
                        ["nazwa"] = name,
                        ["wart"] = amountGrosz,
                    }
                });
            }
        }

        var sumaOpust = discounts.Sum(d => d.AmountGrosz);

        var payload = new JsonObject
        {
            ["dokument"] = new JsonObject
            {
                ["paragon"] = new JsonObject
                {
                    ["nrDok"] = documentNumber,
                    ["nrKasy"] = storeId,
                    ["zakSprzed"] = saleTimestamp.ToString("o", CultureInfo.InvariantCulture),
                    ["podsum"] = new JsonObject
                    {
                        ["sumaBrutto"] = totalGrosz,
                        ["sumaOpust"] = sumaOpust,
                    },
                    ["pozycja"] = pozycja,
                }
            }
        };

        var expected = new Receipt(documentNumber, storeId, saleTimestamp, totalGrosz, lineItems, discounts);
        return new GeneratedReceipt(expected, payload.ToJsonString(), sumaOpust);
    }

    private sealed record GeneratedReceipt(Receipt Expected, string PayloadJson, int SumaOpust);

    private string WriteReceiptFile(string jwt) => WriteTempFile($"{{\"data\":\"{jwt}\"}}");

    private string WriteTempFile(string content)
    {
        var filePath = Path.Combine(Directory.GetCurrentDirectory(), $"eparagon-{Guid.NewGuid()}.json");
        File.WriteAllText(filePath, content);
        _tempFiles.Add(filePath);
        return filePath;
    }

    private static string BuildJwt(string payloadJson)
    {
        var header = Base64UrlEncode("""{"alg":"RS256","typ":"JWT"}""");
        var payload = Base64UrlEncode(payloadJson);
        var signature = Base64UrlEncode("signature");
        return $"{header}.{payload}.{signature}";
    }

    private static string Base64UrlEncode(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
