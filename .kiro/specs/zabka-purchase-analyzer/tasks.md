# Implementation Plan: Żabka Purchase Analyzer

## Overview

This document outlines the implementation tasks for the Żabka Purchase Analyzer MVP, a .NET solution comprising a core library for receipt parsing, storage, and analytics, and a CLI application that supports both direct command execution and interactive mode.

## Tasks

## Implementation Tasks

### 1. Project Setup and Infrastructure

- [x] 1.1 Create solution with two projects: `ZabkaPurchaseAnalyzer.Core` (class library) and `ZabkaPurchaseAnalyzer.Cli` (console app)
- [x] 1.2 Add NuGet dependencies: `Microsoft.Data.Sqlite`, `System.IdentityModel.Tokens.Jwt`, `System.CommandLine` (or `McMaster.Extensions.CommandLineUtils`), `FsCheck` or `Hedgehog` (for property tests)
- [x] 1.3 Configure SQLite connection string and ensure database file location is configurable

_Requirements: 9.1, 9.2_

### 2. Core Data Models

- [x] 2.1 Define `Result<TOk, TErr>` discriminated union type for error handling
- [x] 2.2 Define domain records: `Receipt`, `LineItem`, `Discount`, `NutritionRecord`, `PeriodSpend`, `ProductRank`
- [x] 2.3 Define error records: `ParseError`, `ArchiveError`, `DuplicateError`, `DatabaseError`, `ValidationError`, `OcrError`, `ScraperError`, `ExportError`

_Requirements: 2.5, 3.2, 6.4, 8.1_

### 3. Database Layer

- [x] 3.1 Implement `IDbInitializer` with SQL schema for receipts, line_items, discounts, nutrition_records, scraper_state tables
- [x] 3.2 Implement `IReceiptRepository` with Exists, Insert, GetAll, GetByDateRange methods
- [x] 3.3 Implement `INutritionRepository` with Get and Upsert methods
- [x] 3.4 Add indexes on `receipts.sale_timestamp` and `line_items.name COLLATE NOCASE`
- [x] 3.5 Write integration tests for database initialisation and CRUD operations

_Requirements: 9.1, 9.2, 9.3, 3.1, 3.3, 6.3_

### 4. JWT Decoding and Receipt Parsing

- [ ] 4.1 Implement `IReceiptParser.Parse` that reads JSON file, extracts `data` JWT field, and decodes the payload
- [ ] 4.2 Implement extraction of receipt header fields: `nrDok`, `zakSprzed`, `nrKasy`, `podsum.sumaBrutto`
- [ ] 4.3 Implement extraction of `towar` entries into `LineItem` records
- [ ] 4.4 Implement discount association: each `rabat` entry links to the preceding `towar` entry
- [ ] 4.5 Implement error handling for malformed JWT and missing required fields
- [ ] 4.6 Write unit tests for parser with sample receipt JSON

_Requirements: 2.1, 2.2, 2.3, 2.4, 2.5, 2.6_

### 5. Receipt Archiver

- [ ] 5.1 Implement `IReceiptArchiver.Archive` that copies source file to archive folder
- [ ] 5.2 Implement Unix timestamp filename generation from `zakSprzed` using Europe/Warsaw timezone
- [ ] 5.3 Implement `Exists` check and skip-if-exists logic
- [ ] 5.4 Write property tests for timestamp consistency (including DST edge cases)
- [ ] 5.5 Write property tests for file content preservation

_Requirements: 1.1, 1.2, 1.3, 1.4, 1.5_

### 6. Analytics Queries

- [ ] 6.1 Implement `ISpendAnalytics.GetMonthlySpend` with optional date range filter
- [ ] 6.2 Implement `ISpendAnalytics.GetWeeklySpend` with ISO week calculation and optional date range filter
- [ ] 6.3 Implement `IProductFrequency.GetTopProducts` with case-insensitive grouping and limit
- [ ] 6.4 Implement `IProductFrequency.GetLeastProducts` with case-insensitive grouping and limit
- [ ] 6.5 Write unit tests with sample datasets covering edge cases

_Requirements: 4.1, 4.2, 4.3, 4.4, 5.1, 5.2, 5.3, 5.4, 5.5_

### 7. Nutrition Client and OCR

- [ ] 7.1 Define `INutritionClient` interface with Get and Upsert methods
- [ ] 7.2 Implement `LocalNutritionClient` that wraps `INutritionRepository` (MVP: no remote fallback)
- [ ] 7.3 Define `IOcrService` interface for nutrition table OCR
- [ ] 7.4 Implement stub `IOcrService` that returns not-implemented error (OCR integration deferred)
- [ ] 7.5 Write unit tests for nutrition client upsert behaviour

_Requirements: 6.3, 6.5, 7.1, 7.2, 7.4_

### 8. JSON Exporter

- [ ] 8.1 Implement `IJsonExporter.ExportReceipts` that serialises all receipts with line items and discounts
- [ ] 8.2 Implement `IJsonExporter.ExportNutrition` that serialises all nutrition records
- [ ] 8.3 Configure JSON output with camelCase property names and UTF-8 encoding
- [ ] 8.4 Implement default filename generation with export type and ISO 8601 date stamp
- [ ] 8.5 Write property tests for JSON round-trip (export then re-import produces equivalent data)

_Requirements: 8.1, 8.2, 8.3, 8.4, 8.5_

### 9. Scraper Interface (Boundary)

- [ ] 9.1 Define `IScraper` interface with SyncAsync, GetLastPulledTimestamp, SetLastPulledTimestamp methods
- [ ] 9.2 Define `SyncResult` and `ScraperError` records
- [ ] 9.3 Implement `NullScraper` stub that returns empty result (Playwright implementation deferred to separate analysis)
- [ ] 9.4 Implement persistent storage of `last_pulled_timestamp` in `scraper_state` table

_Requirements: 11.1, 11.2, 11.4_

### 10. CLI Application

- [ ] 10.1 Implement command-line parser with support for all commands: sync, import, analytics, top-products, least-products, nutrition, export
- [ ] 10.2 Implement `--help` flag that displays command list and descriptions
- [ ] 10.3 Implement interactive mode fallback when no arguments provided: display menu, prompt for action selection
- [ ] 10.4 Implement `sync` command that invokes `IScraper.SyncAsync` and passes files to archiver and parser
- [ ] 10.5 Implement `import <file>` command that archives and parses a single receipt file
- [ ] 10.6 Implement `analytics` command with `--period`, `--from`, `--to` options
- [ ] 10.7 Implement `top-products` and `least-products` commands with `--limit` option
- [ ] 10.8 Implement `nutrition add` interactive prompt for manual entry with validation
- [ ] 10.9 Implement `nutrition ocr` command that invokes IOcrService (deferred: returns not-implemented message)
- [ ] 10.10 Implement `export receipts` and `export nutrition` commands with `--output` option
- [ ] 10.11 Implement exit code handling: 0 for success, non-zero for errors
- [ ] 10.12 Write integration tests for CLI command execution

_Requirements: 10.1, 10.2, 10.3, 10.4, 10.5, 10.6, 11.1, 11.3, 11.5_

### 11. Property-Based Tests

- [ ] 11.1 Write property test for timestamp filename consistency (Property 1)
- [ ] 11.2 Write property test for archive file content preservation (Property 2)
- [ ] 11.3 Write property test for JWT payload round-trip (Property 3)
- [ ] 11.4 Write property test for discount sum invariant (Property 4)
- [ ] 11.5 Write property test for grosz integer invariant (Property 5)
- [ ] 11.6 Write property test for JSON export round-trip (Property 6)

_Requirements: 1.1, 1.3, 1.5, 2.1, 2.4, 2.6, 8.1, 8.2, 8.5_

---

## Notes

- The Scraper (`IScraper`) is implemented as a stub (`NullScraper`) in this MVP. Playwright-based Żappka scraping requires separate detailed analysis and is deferred.
- The OCR service (`IOcrService`) is also a stub in this MVP. Integration with an OCR library or service is deferred.
- Property-based tests use FsCheck or Hedgehog with 100+ iterations per property.

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["1.1", "1.2", "1.3"] },
    { "id": 1, "tasks": ["2.1", "2.2", "2.3"] },
    { "id": 2, "tasks": ["3.1", "3.2", "3.3", "3.4"] },
    { "id": 3, "tasks": ["4.1", "4.2", "4.3", "4.4", "4.5"] },
    { "id": 4, "tasks": ["5.1", "5.2", "5.3"] },
    { "id": 5, "tasks": ["6.1", "6.2", "6.3", "6.4"] },
    { "id": 6, "tasks": ["7.1", "7.2", "7.3", "7.4"] },
    { "id": 7, "tasks": ["8.1", "8.2", "8.3", "8.4"] },
    { "id": 8, "tasks": ["9.1", "9.2", "9.3", "9.4"] },
    { "id": 9, "tasks": ["10.1", "10.2", "10.3", "10.4", "10.5", "10.6", "10.7", "10.8", "10.9", "10.10", "10.11"] },
    { "id": 10, "tasks": ["3.5", "4.6", "5.4", "5.5", "6.5", "7.5", "8.5", "10.12"] },
    { "id": 11, "tasks": ["11.1", "11.2", "11.3", "11.4", "11.5", "11.6"] }
  ]
}
```
