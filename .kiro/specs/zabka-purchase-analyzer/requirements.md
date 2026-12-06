# Requirements Document

## Introduction

The Żabka Purchase Analyzer is a .NET solution comprising two components: a core **Analysis Library** that ingests, decodes, and persists Żabka eParagon (electronic receipt) data, and a **CLI Application** that exposes the library's capabilities through a console interface. The MVP covers receipt ingestion via Playwright-driven Żappka account scraping (noted as requiring separate detailed analysis), receipt parsing, spend analytics, nutritional data management, and JSON export.

## Glossary

| Term | Definition |
|------|------------|
| **Analysis Library** | The .NET class library (`ZabkaPurchaseAnalyzer.Core`) that handles all parsing, storage, and analytics logic |
| **CLI Application** | The .NET console application (`ZabkaPurchaseAnalyzer.Cli`) that provides a command-line interface over the Analysis Library |
| **eParagon** | A Żabka electronic receipt delivered as a JSON file containing a JWT-signed payload in the JPK_KASA_PARAGON_v2-0 format |
| **Receipt Archive** | A local folder storing raw eParagon JSON files as received, one file per receipt |
| **Database** | The local SQLite database in which the Analysis Library stores structured purchase data |
| **Receipt** | A single parsed eParagon, identified by its `nrDok` (document number) and `zakSprzed` (sale timestamp) |
| **Line Item** | A single product row (`towar`) within a Receipt, with name, quantity, unit price, VAT rate, and gross amount |
| **Discount** | A `rabat` row linked to a Line Item, expressing a price reduction in grosz |
| **Nutrition Record** | Manually entered or OCR-extracted nutritional facts (energy, protein, fat, carbohydrates, salt per 100 g/ml) associated with a product name |
| **Scraper** | A Playwright-based component that authenticates to the user's Żappka account and downloads eParagon JSON files; treated as a separate concern requiring dedicated analysis |
| **Nutrition Client** | An abstraction layer (interface + configurable implementation) responsible for transmitting and caching Nutrition Records; in MVP scope it uses local SQLite caching |
| **grosz** | The smallest Polish currency unit; all monetary values in eParagon files are stored as integers in grosz (100 grosz = 1 PLN) |
| **VAT rate id** | The Polish VAT rate code embedded in Line Items: A = 23 %, B = 8 %, C = 5 %, D = 0 %, E = exempt |

---

## Requirements

### Requirement 1: Receipt File Ingestion

A user needs raw eParagon files stored safely so that parsed data always has an auditable source.

**User Story:** As a user, I want the system to archive each downloaded eParagon JSON file before processing it, so that I always have the original files available for auditing or reprocessing.

#### Acceptance Criteria

1.1 WHEN the Analysis Library receives an eParagon JSON file path, THE Analysis Library SHALL copy the file to the Receipt Archive folder using a filename derived from the receipt's sale timestamp (`zakSprzed`) converted to a Unix timestamp expressed in Polish local time (Europe/Warsaw).

1.2 IF a file with the same timestamp-based name already exists in the Receipt Archive, THEN THE Analysis Library SHALL skip copying and proceed using the existing archived file.

1.3 THE Analysis Library SHALL store Receipt Archive files without modification, preserving the exact byte content of the source file.

1.4 IF the Receipt Archive folder does not exist at startup, THEN THE Analysis Library SHALL create it automatically.

1.5 WHEN generating the Unix timestamp filename, THE Analysis Library SHALL interpret the `zakSprzed` timestamp in Polish local time (Europe/Warsaw) to ensure consistent naming regardless of system timezone settings.

---

### Requirement 2: eParagon Decoding and Parsing

A user needs raw receipt JSON decoded and structured so that individual purchases can be recorded.

**User Story:** As a user, I want each eParagon JSON file decoded and parsed into structured line items, so that I can query and analyse individual purchases.

#### Acceptance Criteria

2.1 WHEN the Analysis Library parses an eParagon file, THE Analysis Library SHALL decode the JWT `data` field and extract the `dokument.paragon` object.

2.2 WHEN the Analysis Library parses an eParagon file, THE Analysis Library SHALL extract the receipt header fields: document number (`nrDok`), sale timestamp (`zakSprzed`), store identifier (`nrKasy`), and total gross amount (`podsum.sumaBrutto`) expressed in grosz.

2.3 WHEN the Analysis Library parses an eParagon file, THE Analysis Library SHALL extract each `towar` (product) entry as a Line Item with name (`nazwa`), quantity (`ilosc`), unit price (`cena`), gross total (`brutto`), unit of measure (`jm`), and VAT rate id (`idStPTU`).

2.4 WHEN a `rabat` (discount) entry follows a `towar` entry in the receipt, THE Analysis Library SHALL associate the discount amount (`wart`) with the preceding Line Item.

2.5 IF an eParagon file cannot be decoded (malformed JWT, missing required fields), THEN THE Analysis Library SHALL record a structured parse error including file path and error description, and SHALL NOT persist partial data for that receipt.

2.6 WHEN parsing an eParagon file, THE Analysis Library SHALL treat all monetary values as integers in grosz.

---

### Requirement 3: Duplicate Detection

A user syncs receipts periodically and needs the system to avoid storing the same receipt twice.

**User Story:** As a user, I want the system to detect when a receipt has already been imported, so that syncing does not create duplicate records.

#### Acceptance Criteria

3.1 WHEN the Analysis Library attempts to persist a parsed Receipt, THE Analysis Library SHALL check whether a receipt with the same document number (`nrDok`) and store identifier (`nrKasy`) already exists in the Database.

3.2 IF a matching receipt already exists in the Database, THEN THE Analysis Library SHALL skip insertion and return a duplicate-detected result to the caller.

3.3 IF no matching receipt exists in the Database, THEN THE Analysis Library SHALL insert the receipt and all its Line Items and Discounts atomically.

---

### Requirement 4: Spend Analytics

A user wants to understand their spending patterns over time.

**User Story:** As a user, I want to query my total spending and transaction counts grouped by time period, so that I can understand my purchasing habits.

#### Acceptance Criteria

4.1 WHEN the CLI Application runs the `analytics` command with a `--period month` flag, THE Analysis Library SHALL return total gross spend in grosz and transaction count for each calendar month present in the Database.

4.2 WHEN the CLI Application runs the `analytics` command with a `--period week` flag, THE Analysis Library SHALL return total gross spend in grosz and transaction count for each ISO calendar week present in the Database.

4.3 WHEN the CLI Application runs the `analytics` command with a `--from` and `--to` date flag pair, THE Analysis Library SHALL filter results to receipts whose `zakSprzed` falls within the inclusive date range.

4.4 IF no receipts exist in the Database for the requested period, THEN THE Analysis Library SHALL return an empty result set rather than an error.

---

### Requirement 5: Product Frequency Analytics

A user wants to know which products they buy most and least often.

**User Story:** As a user, I want to see my most and least frequently purchased products, so that I can understand my preferences and habits.

#### Acceptance Criteria

5.1 WHEN the CLI Application runs the `top-products` command, THE Analysis Library SHALL return a ranked list of product names ordered by total purchase count (sum of quantities) descending.

5.2 WHEN the CLI Application runs the `top-products` command with a `--limit N` flag, THE Analysis Library SHALL return at most N products.

5.3 WHEN the CLI Application runs the `least-products` command, THE Analysis Library SHALL return a ranked list of product names ordered by total purchase count ascending.

5.4 WHEN the CLI Application runs the `least-products` command with a `--limit N` flag, THE Analysis Library SHALL return at most N products.

5.5 WHEN product frequency analytics are computed, THE Analysis Library SHALL match product names case-insensitively.

---

### Requirement 6: Nutritional Data Entry

A user wants to record the nutritional profile of products they buy.

**User Story:** As a user, I want to enter or scan the nutritional information for a product, so that I can track the nutritional value of my purchases.

#### Acceptance Criteria

6.1 WHEN the CLI Application runs the `nutrition add` command, THE CLI Application SHALL prompt for product name, energy (kcal per 100 g/ml), protein (g), total fat (g), carbohydrates (g), and salt (g), and SHALL pass them to the Analysis Library for storage.

6.2 WHERE OCR capture is enabled, WHEN the CLI Application runs the `nutrition ocr` command, THE Analysis Library SHALL capture an image of a nutritional table and use OCR to extract the nutritional values, pre-filling the Nutrition Record for user confirmation.

6.3 WHEN the Analysis Library stores a Nutrition Record, THE Analysis Library SHALL upsert by product name so that re-entry of an existing product updates rather than duplicates the record.

6.4 IF a required nutritional field (energy, protein, fat, carbohydrates, salt) is missing during manual entry, THEN THE CLI Application SHALL display a validation error and SHALL NOT submit the incomplete record to the Analysis Library.

6.5 WHEN the Analysis Library stores or retrieves a Nutrition Record, THE Analysis Library SHALL route the operation through the Nutrition Client interface.

---

### Requirement 7: Nutritional Data Caching

The Nutrition Client must work reliably without a live server connection.

**User Story:** As a developer, I want the Nutrition Client to cache records locally, so that the application functions offline and reduces unnecessary remote calls.

#### Acceptance Criteria

7.1 WHEN the Nutrition Client stores a Nutrition Record, THE Nutrition Client SHALL write the record to the local SQLite cache before returning success to the caller.

7.2 WHEN the Nutrition Client retrieves a Nutrition Record by product name, THE Nutrition Client SHALL return the locally cached record if one exists, without making a remote call.

7.3 IF no local cache entry exists and a remote endpoint is configured, THEN THE Nutrition Client SHALL attempt to fetch the record remotely and cache the result upon success.

7.4 IF both local cache and remote fetch fail, THEN THE Nutrition Client SHALL return a not-found result to the caller.

---

### Requirement 8: Data Export

A user wants to extract their data for use in other tools.

**User Story:** As a user, I want to export my purchase history and nutritional data as JSON, so that I can use the data in other applications.

#### Acceptance Criteria

8.1 WHEN the CLI Application runs the `export receipts` command, THE Analysis Library SHALL serialize all stored Receipts, their Line Items, and associated Discounts to a single JSON file.

8.2 WHEN the CLI Application runs the `export nutrition` command, THE Analysis Library SHALL serialize all stored Nutrition Records to a single JSON file.

8.3 WHEN the CLI Application runs an export command with an `--output` flag, THE CLI Application SHALL write the JSON file to the specified path.

8.4 IF no `--output` flag is provided, THE CLI Application SHALL write the JSON file to the current working directory using a default filename that includes the export type and an ISO 8601 date stamp.

8.5 THE Analysis Library SHALL produce export JSON that is valid UTF-8 and uses camelCase property names.

---

### Requirement 9: Database Initialisation

The application must set up its own storage without requiring manual database administration.

**User Story:** As a user, I want the database to be created and migrated automatically on first run, so that I do not need to set up anything manually.

#### Acceptance Criteria

9.1 WHEN the Analysis Library is initialised with a database connection string, THE Analysis Library SHALL create all required tables and indexes if they do not already exist.

9.2 WHEN the Analysis Library is initialised, THE Analysis Library SHALL apply any pending schema migrations before accepting other operations.

9.3 IF database initialisation fails, THEN THE Analysis Library SHALL propagate a descriptive exception and SHALL NOT proceed with any read or write operations.

---

### Requirement 10: CLI UX and Error Reporting

The CLI Application must be usable without reading documentation for basic tasks.

**User Story:** As a user, I want clear help text and actionable error messages, so that I can operate the tool without consulting external documentation.

#### Acceptance Criteria

10.1 WHEN the CLI Application is invoked with command-line arguments, THE CLI Application SHALL execute the specified command directly.

10.2 WHEN the CLI Application is invoked with `--help`, THE CLI Application SHALL print a list of available commands and their descriptions.

10.3 WHEN the CLI Application is invoked with no arguments, THE CLI Application SHALL fall back to an interactive mode that displays a prompt listing available actions (sync, import, analytics, top-products, least-products, nutrition, export) and SHALL wait for the user to select an action before proceeding.

10.4 WHEN the CLI Application is invoked with an unrecognised command, THE CLI Application SHALL print an error message indicating the unrecognised command and exit with a non-zero exit code.

10.5 IF an Analysis Library operation returns a parse error or duplicate-detected result, THEN THE CLI Application SHALL display the error details to the user and exit with a non-zero exit code.

10.6 WHEN the CLI Application completes a command successfully, THE CLI Application SHALL exit with exit code 0.

---

### Requirement 11: Receipt Scraping (Scope Boundary)

Automated receipt download from the Żappka account is part of the overall system but requires separate detailed analysis.

**User Story:** As a user, I want the system to download new receipts from my Żappka account automatically, so that I do not need to export them manually.

#### Acceptance Criteria

11.1 WHEN the CLI Application runs the `sync` command, THE CLI Application SHALL invoke the Scraper component to authenticate with the user's Żappka account using Playwright and download any new eParagon JSON files.

11.2 WHEN the Scraper begins a sync, THE Scraper SHALL read the last-pulled receipt timestamp from persistent storage and SHALL only request receipts dated after that timestamp to minimise duplicate downloads.

11.3 WHEN the Scraper completes a sync, THE CLI Application SHALL pass each downloaded file path to the Analysis Library for archiving and parsing per Requirements 1–3.

11.4 WHEN the Scraper completes a sync, THE Scraper SHALL update the last-pulled receipt timestamp in persistent storage to the most recent receipt's `zakSprzed` value.

11.5 IF the Żappka session has expired, THEN THE Scraper SHALL prompt the user to re-authenticate before continuing.

> **Note:** The Scraper's internal implementation — including authentication flow, session management, and eParagon endpoint discovery — requires a separate dedicated analysis and is intentionally left as an interface boundary in this MVP spec.
