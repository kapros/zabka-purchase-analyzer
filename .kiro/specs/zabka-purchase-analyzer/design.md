# Design Document

## Overview

The Żabka Purchase Analyzer is a .NET solution consisting of two projects: a core library (`ZabkaPurchaseAnalyzer.Core`) and a CLI application (`ZabkaPurchaseAnalyzer.Cli`). The library handles receipt parsing, storage, and analytics; the CLI provides both direct command execution and an interactive fallback mode.

### Key Decisions

| Decision | Rationale |
|----------|-----------|
| SQLite for storage | Zero-admin, single-file database, well-supported in .NET via `Microsoft.Data.Sqlite`. Suitable for the expected data volume (thousands of receipts). |
| Grosz as integer throughout | Avoids floating-point rounding errors. All monetary values stored and computed as integers. |
| JWT decoding without verification | The eParagon JWT is treated as an envelope; we decode the payload but do not verify the signature (trusted source from Żappka). |
| Receipt archive with Unix timestamp filenames | Guarantees unique, sortable filenames; derived from `zakSprzed` in Polish timezone for consistency. |
| Nutrition Client as an interface | Enables future server-backed implementations while MVP uses local SQLite cache. |
| Scraper as interface boundary | Playwright-based scraping is complex and unstable; kept behind an interface for testability and future refinement. |
| CLI dual-mode (direct + interactive) | Supports both scripted usage and ad-hoc exploration without memorising commands. |

---

## Architecture

```mermaid
flowchart TB
    subgraph CLI["ZabkaPurchaseAnalyzer.Cli"]
        CM[Command Parser]
        IM[Interactive Menu]
        HD[Help Display]
    end

    subgraph Core["ZabkaPurchaseAnalyzer.Core"]
        subgraph Parsing["Parsing Layer"]
            JD[JWT Decoder]
            RP[Receipt Parser]
        end

        subgraph Storage["Storage Layer"]
            RA[Receipt Archiver]
            DB[(SQLite Database)]
            NC[Nutrition Client]
            LC[Local Cache]
        end

        subgraph Analytics["Analytics Layer"]
            SA[Spend Analytics]
            PF[Product Frequency]
        end

        subgraph Export["Export Layer"]
            JE[JSON Exporter]
        end
    end

    subgraph External["External"]
        SC[Scraper Interface]
        OCR[OCR Service]
    end

    CM --> RP
    IM --> RP
    RP --> JD
    RP --> RA
    RA --> DB
    RP --> DB
    SA --> DB
    PF --> DB
    JE --> DB
    NC --> LC
    NC --> SC
    SC --> RA
    OCR --> NC
```

---

## Components and Interfaces

### ZabkaPurchaseAnalyzer.Core

#### IReceiptParser

Responsible for decoding JWT and extracting structured receipt data.

```csharp
public interface IReceiptParser
{
    Result<Receipt, ParseError> Parse(string filePath);
    Result<Receipt, ParseError> ParseFromJwt(string jwtPayload);
}

public record Receipt(
    long DocumentNumber,
    string StoreId,
    DateTimeOffset SaleTimestamp,
    int TotalGrosz,
    IReadOnlyList<LineItem> LineItems,
    IReadOnlyList<Discount> Discounts
);

public record LineItem(
    string Name,
    decimal Quantity,
    int UnitPriceGrosz,
    int GrossTotalGrosz,
    string UnitOfMeasure,
    string VatRateId
);

public record Discount(
    string ProductName,
    int AmountGrosz
);

public record ParseError(
    string FilePath,
    string Description
);
```

#### IReceiptArchiver

Handles archiving raw JSON files with timestamp-based naming.

```csharp
public interface IReceiptArchiver
{
    Result<ArchivedReceipt, ArchiveError> Archive(string sourceFilePath, DateTimeOffset saleTimestamp);
    bool Exists(DateTimeOffset saleTimestamp);
    string GetArchivePath(DateTimeOffset saleTimestamp);
}

public record ArchivedReceipt(
    string OriginalPath,
    string ArchivedPath,
    long UnixTimestamp
);
```

#### IReceiptRepository

Database operations for receipts, line items, and discounts.

```csharp
public interface IReceiptRepository
{
    Result<bool, DuplicateError> Exists(long documentNumber, string storeId);
    Result<Unit, DatabaseError> Insert(Receipt receipt);
    Result<IReadOnlyList<Receipt>, DatabaseError> GetAll();
    Result<IReadOnlyList<Receipt>, DatabaseError> GetByDateRange(DateTimeOffset from, DateTimeOffset to);
}

public record DuplicateError(long DocumentNumber, string StoreId);
```

#### INutritionClient

Abstraction for nutrition data storage and retrieval, with caching.

```csharp
public interface INutritionClient
{
    Result<NutritionRecord, NotFoundError> Get(string productName);
    Result<Unit, ValidationError> Upsert(NutritionRecord record);
}

public record NutritionRecord(
    string ProductName,
    int EnergyKcal,
    decimal ProteinGrams,
    decimal FatGrams,
    decimal CarbohydratesGrams,
    decimal SaltGrams
);
```

#### IOcrService

OCR extraction from nutritional table images.

```csharp
public interface IOcrService
{
    Task<Result<NutritionRecord, OcrError>> ExtractNutritionAsync(Stream imageStream);
}

public record OcrError(string Description);
```

#### ISpendAnalytics

Spend aggregation queries.

```csharp
public interface ISpendAnalytics
{
    Result<IReadOnlyList<PeriodSpend>, DatabaseError> GetMonthlySpend(DateTimeOffset? from = null, DateTimeOffset? to = null);
    Result<IReadOnlyList<PeriodSpend>, DatabaseError> GetWeeklySpend(DateTimeOffset? from = null, DateTimeOffset? to = null);
}

public record PeriodSpend(
    int Year,
    int PeriodNumber, // Month (1-12) or ISO Week (1-53)
    int TotalGrosz,
    int TransactionCount
);
```

#### IProductFrequency

Product ranking queries.

```csharp
public interface IProductFrequency
{
    Result<IReadOnlyList<ProductRank>, DatabaseError> GetTopProducts(int limit);
    Result<IReadOnlyList<ProductRank>, DatabaseError> GetLeastProducts(int limit);
}

public record ProductRank(
    string ProductName,
    decimal TotalQuantity
);
```

#### IJsonExporter

JSON export operations.

```csharp
public interface IJsonExporter
{
    Result<string, ExportError> ExportReceipts(string? outputPath = null);
    Result<string, ExportError> ExportNutrition(string? outputPath = null);
}
```

#### IScraper

Playwright-based Żappka scraping (interface boundary).

```csharp
public interface IScraper
{
    Task<Result<SyncResult, ScraperError>> SyncAsync();
    DateTimeOffset? GetLastPulledTimestamp();
    void SetLastPulledTimestamp(DateTimeOffset timestamp);
}

public record SyncResult(
    IReadOnlyList<string> DownloadedFilePaths,
    int NewReceiptsCount
);

public record ScraperError(string Description);
```

---

### ZabkaPurchaseAnalyzer.Cli

#### Command Structure

```
zabka-analyzer [command] [options]

Commands:
  sync                    Download new receipts from Żappka
  import <file>           Import a single eParagon JSON file
  analytics               Show spend analytics
    --period <month|week> Group by month or week
    --from <date>         Start date (yyyy-MM-dd)
    --to <date>           End date (yyyy-MM-dd)
  top-products            Show most frequently purchased products
    --limit <n>           Number of products to show (default: 10)
  least-products          Show least frequently purchased products
    --limit <n>           Number of products to show (default: 10)
  nutrition               Manage nutrition data
    add                   Manually add nutrition record
    ocr                   Capture and OCR a nutrition table image
  export                  Export data
    receipts              Export all receipts as JSON
    nutrition             Export all nutrition records as JSON
    --output <path>       Output file path
```

#### Interactive Mode

When invoked without arguments, the CLI displays:

```
Żabka Purchase Analyzer

What would you like to do?
  1. Sync receipts from Żappka
  2. Import receipt from file
  3. View spend analytics
  4. View top products
  5. View least products
  6. Manage nutrition data
  7. Export data
  8. Exit

Enter choice (1-8):
```

---

## Data Models

### SQLite Schema

```sql
-- Receipts
CREATE TABLE IF NOT EXISTS receipts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    document_number INTEGER NOT NULL,
    store_id TEXT NOT NULL,
    sale_timestamp TEXT NOT NULL,
    total_grosz INTEGER NOT NULL,
    UNIQUE(document_number, store_id)
);

CREATE INDEX IF NOT EXISTS idx_receipts_timestamp ON receipts(sale_timestamp);

-- Line items
CREATE TABLE IF NOT EXISTS line_items (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    receipt_id INTEGER NOT NULL,
    name TEXT NOT NULL,
    quantity REAL NOT NULL,
    unit_price_grosz INTEGER NOT NULL,
    gross_total_grosz INTEGER NOT NULL,
    unit_of_measure TEXT NOT NULL,
    vat_rate_id TEXT NOT NULL,
    FOREIGN KEY (receipt_id) REFERENCES receipts(id) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_line_items_name ON line_items(name COLLATE NOCASE);

-- Discounts
CREATE TABLE IF NOT EXISTS discounts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    receipt_id INTEGER NOT NULL,
    product_name TEXT NOT NULL,
    amount_grosz INTEGER NOT NULL,
    FOREIGN KEY (receipt_id) REFERENCES receipts(id) ON DELETE CASCADE
);

-- Nutrition records
CREATE TABLE IF NOT EXISTS nutrition_records (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    product_name TEXT NOT NULL UNIQUE,
    energy_kcal INTEGER NOT NULL,
    protein_grams REAL NOT NULL,
    fat_grams REAL NOT NULL,
    carbohydrates_grams REAL NOT NULL,
    salt_grams REAL NOT NULL
);

-- Scraper state
CREATE TABLE IF NOT EXISTS scraper_state (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);

-- Insert default last_pulled_timestamp if not exists
INSERT OR IGNORE INTO scraper_state (key, value)
VALUES ('last_pulled_timestamp', '0');
```

---

## Error Handling

### Result Type

All operations return a `Result<T, E>` discriminated union to avoid exceptions for expected failure cases.

```csharp
public readonly record struct Result<TOk, TErr>
{
    public readonly TOk? Ok;
    public readonly TErr? Error;
    public bool IsOk => Error is null;

    public static Result<TOk, TErr> Success(TOk value) => new(value);
    public static Result<TOk, TErr> Fail(TErr error) => new(error);

    private Result(TOk ok) => Ok = ok;
    private Result(TErr error) => Error = error;
}
```

### Error Propagation

- **Parse errors**: Returned to caller, logged, and displayed to user with file path and description.
- **Duplicate receipts**: Returned as `DuplicateError` result; CLI displays friendly message.
- **Database errors**: Logged with stack trace; CLI displays generic error message.
- **OCR failures**: Returned as `OcrError`; CLI prompts user to enter data manually.

---

## Testing Strategy

### Unit Tests

- JWT decoding and receipt parsing logic
- Timestamp filename generation (including DST edge cases)
- Discount association logic
- Analytics queries (with in-memory SQLite)

### Integration Tests

- End-to-end receipt import flow
- Database initialisation and migration
- Nutrition Client caching behaviour
- CLI command execution

### Property-Based Tests

See Correctness Properties section below.

### Smoke Tests

- OCR service with sample nutrition table images
- Scraper sync with live Żappka account (manual, not automated)

---

## Correctness Properties

The following properties will be verified using property-based testing (100+ iterations each) with a library such as FsCheck or Hedgehog for .NET.

### Property 1: Timestamp Filename Consistency

**Validates: Requirements 1.1, 1.5**

For any valid `DateTimeOffset` representing a receipt sale timestamp, the Unix timestamp filename generated from it is deterministic and consistent regardless of the system's local timezone.

```
forall (timestamp: DateTimeOffset) .
  let unix = toUnixTimestampPolish(timestamp)
  in fromUnixTimestampPolish(unix) = timestamp (in Europe/Warsaw)
```

### Property 2: Archive File Content Preservation

**Validates: Requirement 1.3**

For any byte array representing a receipt file, archiving and re-reading the file produces the exact same bytes.

```
forall (content: byte[]) .
  let archived = archive(content)
  in read(archived) = content
```

### Property 3: JWT Payload Round-Trip

**Validates: Requirement 2.1**

For any valid eParagon JWT payload (base64url-encoded JSON), decoding and re-encoding produces the same JSON structure (modulo whitespace).

```
forall (payload: JwtPayload) .
  let encoded = encode(payload)
  in decode(encoded) = payload
```

### Property 4: Discount Sum Invariant

**Validates: Requirement 2.4**

For any parsed receipt, the sum of all discount amounts equals the `sumaOpust` (total discounts) field in the receipt summary.

```
forall (receipt: Receipt) .
  sum(receipt.Discounts.map(_.AmountGrosz)) = receipt.Summary.SumaOpust
```

### Property 5: Grosz Integer Invariant

**Validates: Requirement 2.6**

For any parsed receipt, all monetary values (prices, totals, discounts) are integers representing grosz.

```
forall (receipt: Receipt) .
  isInteger(receipt.TotalGrosz) /\
  forall (item: LineItem) . isInteger(item.UnitPriceGrosz) /\ isInteger(item.GrossTotalGrosz) /\
  forall (discount: Discount) . isInteger(discount.AmountGrosz)
```

### Property 6: JSON Export Round-Trip

**Validates: Requirements 8.1, 8.2, 8.5**

For any set of stored receipts and nutrition records, exporting to JSON and re-importing produces equivalent data.

```
forall (receipts: Receipt[], nutrition: NutritionRecord[]) .
  let exported = exportToJson(receipts, nutrition)
  in importFromJson(exported) = (receipts, nutrition)
```

---

## Task Plan

See [tasks.md](kiro-spec://create?featureName=zabka-purchase-analyzer&documentType=tasks).
