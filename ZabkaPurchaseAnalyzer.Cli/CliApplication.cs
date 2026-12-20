namespace ZabkaPurchaseAnalyzer.Cli;

using System.Globalization;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Domain;
using ZabkaPurchaseAnalyzer.Core.Errors;

/// <summary>
/// Executes Żabka Purchase Analyzer commands from the command line, falling back to an
/// interactive menu when invoked without arguments.
/// </summary>
public sealed class CliApplication
{
    private const int SuccessExitCode = 0;
    private const int ErrorExitCode = 1;
    private const int DefaultProductLimit = 10;

    private readonly CliDependencies _dependencies;
    private readonly TextWriter _output;
    private readonly TextReader _input;

    /// <summary>
    /// Initializes a new instance of the <see cref="CliApplication"/> class.
    /// </summary>
    /// <param name="dependencies">The analysis library services the CLI dispatches to.</param>
    /// <param name="output">The writer used for all user-facing output.</param>
    /// <param name="input">The reader used for interactive input.</param>
    public CliApplication(CliDependencies dependencies, TextWriter output, TextReader input)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);

        _dependencies = dependencies;
        _output = output;
        _input = input;
    }

    /// <summary>
    /// Runs the CLI, dispatching to a command or the interactive menu.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The process exit code: 0 for success, non-zero for errors.</returns>
    public async Task<int> RunAsync(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length > 0 && IsHelpRequest(args))
        {
            PrintHelp();
            return SuccessExitCode;
        }

        var initialization = _dependencies.DbInitializer.Initialize(_dependencies.ConnectionString);
        if (!initialization.IsOk)
        {
            Error($"Database initialisation failed: {initialization.Error!.Message}");
            return ErrorExitCode;
        }

        if (args.Length == 0)
        {
            return await RunInteractiveAsync();
        }

        return await ExecuteAsync(args);
    }

    private async Task<int> ExecuteAsync(string[] args)
    {
        var command = args[0];
        var rest = args.Skip(1).ToArray();

        return command.ToLowerInvariant() switch
        {
            "sync" => await SyncAsync(),
            "import" => await ImportCommandAsync(rest),
            "analytics" => await AnalyticsCommandAsync(rest),
            "top-products" => await ProductsCommandAsync(rest, top: true),
            "least-products" => await ProductsCommandAsync(rest, top: false),
            "nutrition" => await NutritionCommandAsync(rest),
            "export" => await ExportCommandAsync(rest),
            _ => UnknownCommand(command),
        };
    }

    private static bool IsHelpRequest(string[] args) =>
        args.Any(arg => arg is "--help" or "-h" or "help");

    private int UnknownCommand(string command)
    {
        Error($"Unrecognised command '{command}'.");
        _output.WriteLine("Run 'zabka-analyzer --help' to see the available commands.");
        return ErrorExitCode;
    }

    // ----- Commands -----------------------------------------------------------------

    private async Task<int> SyncAsync()
    {
        var sync = await _dependencies.Scraper.SyncAsync();
        if (!sync.IsOk)
        {
            Error($"Sync failed: {sync.Error!.Description}");
            return ErrorExitCode;
        }

        var result = sync.Ok!;
        _output.WriteLine($"Sync complete. Downloaded {result.NewReceiptsCount} new receipt(s).");

        var imported = 0;
        var duplicates = 0;
        var failures = 0;

        foreach (var path in result.DownloadedFilePaths)
        {
            switch (ImportOne(path))
            {
                case ImportOutcome.Imported:
                    imported++;
                    break;
                case ImportOutcome.Duplicate:
                    duplicates++;
                    break;
                default:
                    failures++;
                    break;
            }
        }

        _output.WriteLine($"Imported {imported}, skipped {duplicates} duplicate(s), {failures} failure(s).");
        return failures > 0 ? ErrorExitCode : SuccessExitCode;
    }

    private Task<int> ImportCommandAsync(string[] args)
    {
        if (args.Length == 0 || string.IsNullOrWhiteSpace(args[0]))
        {
            Error("A file path is required. Usage: import <file>");
            return Task.FromResult(ErrorExitCode);
        }

        var outcome = ImportOne(args[0]);
        return Task.FromResult(outcome == ImportOutcome.Imported ? SuccessExitCode : ErrorExitCode);
    }

    private ImportOutcome ImportOne(string filePath)
    {
        var parsed = _dependencies.Parser.Parse(filePath);
        if (!parsed.IsOk)
        {
            Error($"Parse error in '{parsed.Error!.FilePath}': {parsed.Error.Description}");
            return ImportOutcome.Failed;
        }

        var receipt = parsed.Ok!;

        var archived = _dependencies.Archiver.Archive(filePath, receipt.SaleTimestamp);
        if (!archived.IsOk)
        {
            Error($"Archive error: {archived.Error!.Description}");
            return ImportOutcome.Failed;
        }

        var exists = _dependencies.ReceiptRepository.Exists(receipt.DocumentNumber, receipt.StoreId);
        if (!exists.IsOk)
        {
            Error($"Database error: {exists.Error!.Message}");
            return ImportOutcome.Failed;
        }

        if (exists.Ok)
        {
            Error($"Duplicate receipt: document {receipt.DocumentNumber} at store '{receipt.StoreId}' is already imported.");
            return ImportOutcome.Duplicate;
        }

        var insert = _dependencies.ReceiptRepository.Insert(receipt);
        if (!insert.IsOk)
        {
            Error($"Database error: {insert.Error!.Message}");
            return ImportOutcome.Failed;
        }

        _output.WriteLine(
            $"Imported receipt {receipt.DocumentNumber} ({receipt.LineItems.Count} item(s), total {FormatPln(receipt.TotalGrosz)} PLN).");
        _output.WriteLine($"Archived to: {archived.Ok!.ArchivedPath}");
        return ImportOutcome.Imported;
    }

    private Task<int> AnalyticsCommandAsync(string[] args)
    {
        var parsed = ParsedArguments.Parse(args);
        if (parsed.Error is not null)
        {
            Error(parsed.Error);
            return Task.FromResult(ErrorExitCode);
        }

        var period = parsed.GetOption("period")?.ToLowerInvariant() ?? "month";
        if (period is not ("month" or "week"))
        {
            Error($"Invalid --period value '{period}'. Expected 'month' or 'week'.");
            return Task.FromResult(ErrorExitCode);
        }

        if (!TryParseDate(parsed.GetOption("from"), endOfDay: false, out var from) ||
            !TryParseDate(parsed.GetOption("to"), endOfDay: true, out var to))
        {
            Error("Invalid date. Use the yyyy-MM-dd format for --from and --to.");
            return Task.FromResult(ErrorExitCode);
        }

        return Task.FromResult(ReportSpend(period, from, to));
    }

    private int ReportSpend(string period, DateTimeOffset? from, DateTimeOffset? to)
    {
        var result = period == "week"
            ? _dependencies.SpendAnalytics.GetWeeklySpend(from, to)
            : _dependencies.SpendAnalytics.GetMonthlySpend(from, to);

        if (!result.IsOk)
        {
            Error($"Database error: {result.Error!.Message}");
            return ErrorExitCode;
        }

        var periods = result.Ok!;
        if (periods.Count == 0)
        {
            _output.WriteLine("No receipts found for the requested period.");
            return SuccessExitCode;
        }

        _output.WriteLine($"{"Period",-12}{"Total (PLN)",14}{"Transactions",16}");
        foreach (var entry in periods)
        {
            var label = period == "week"
                ? $"{entry.Year:D4}-W{entry.PeriodNumber:D2}"
                : $"{entry.Year:D4}-{entry.PeriodNumber:D2}";

            _output.WriteLine($"{label,-12}{FormatPln(entry.TotalGrosz),14}{entry.TransactionCount,16}");
        }

        return SuccessExitCode;
    }

    private Task<int> ProductsCommandAsync(string[] args, bool top)
    {
        var parsed = ParsedArguments.Parse(args);
        if (parsed.Error is not null)
        {
            Error(parsed.Error);
            return Task.FromResult(ErrorExitCode);
        }

        var limit = DefaultProductLimit;
        if (parsed.GetOption("limit") is { } limitValue &&
            (!int.TryParse(limitValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out limit) || limit <= 0))
        {
            Error($"Invalid --limit value '{limitValue}'. Expected a positive integer.");
            return Task.FromResult(ErrorExitCode);
        }

        var result = top
            ? _dependencies.ProductFrequency.GetTopProducts(limit)
            : _dependencies.ProductFrequency.GetLeastProducts(limit);

        if (!result.IsOk)
        {
            Error($"Database error: {result.Error!.Message}");
            return Task.FromResult(ErrorExitCode);
        }

        var products = result.Ok!;
        if (products.Count == 0)
        {
            _output.WriteLine("No products found.");
            return Task.FromResult(SuccessExitCode);
        }

        _output.WriteLine(top
            ? $"Top {products.Count} product(s) by quantity:"
            : $"Least {products.Count} product(s) by quantity:");

        var rank = 1;
        foreach (var product in products)
        {
            _output.WriteLine($"{rank,3}. {product.ProductName,-40}{product.TotalQuantity.ToString("0.##", CultureInfo.InvariantCulture),10}");
            rank++;
        }

        return Task.FromResult(SuccessExitCode);
    }

    private async Task<int> NutritionCommandAsync(string[] args)
    {
        if (args.Length == 0)
        {
            Error("A nutrition subcommand is required. Usage: nutrition <add|ocr>");
            return ErrorExitCode;
        }

        var subcommand = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        return subcommand switch
        {
            "add" => await NutritionAddAsync(),
            "ocr" => await NutritionOcrAsync(rest.FirstOrDefault()),
            _ => UnknownNutritionSubcommand(subcommand),
        };
    }

    private int UnknownNutritionSubcommand(string subcommand)
    {
        Error($"Unrecognised nutrition subcommand '{subcommand}'. Expected 'add' or 'ocr'.");
        return ErrorExitCode;
    }

    private async Task<int> NutritionAddAsync()
    {
        var productName = Prompt("Product name: ");
        if (string.IsNullOrWhiteSpace(productName))
        {
            Error("Validation error: product name is required.");
            return ErrorExitCode;
        }

        var energyText = Prompt("Energy (kcal per 100 g/ml): ");
        var proteinText = Prompt("Protein (g per 100 g/ml): ");
        var fatText = Prompt("Fat (g per 100 g/ml): ");
        var carbohydratesText = Prompt("Carbohydrates (g per 100 g/ml): ");
        var saltText = Prompt("Salt (g per 100 g/ml): ");

        if (!int.TryParse(energyText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var energy) || energy < 0)
        {
            Error("Validation error: energy must be a non-negative integer.");
            return ErrorExitCode;
        }

        if (!TryParseDecimal(proteinText, out var protein) ||
            !TryParseDecimal(fatText, out var fat) ||
            !TryParseDecimal(carbohydratesText, out var carbohydrates) ||
            !TryParseDecimal(saltText, out var salt))
        {
            Error("Validation error: protein, fat, carbohydrates and salt must be non-negative numbers.");
            return ErrorExitCode;
        }

        var record = new NutritionRecord(
            ProductName: productName.Trim(),
            EnergyKcal: energy,
            ProteinGrams: protein,
            FatGrams: fat,
            CarbohydratesGrams: carbohydrates,
            SaltGrams: salt);

        var upsert = _dependencies.NutritionClient.Upsert(record);
        if (!upsert.IsOk)
        {
            Error($"Database error: {upsert.Error!.Message}");
            return ErrorExitCode;
        }

        _output.WriteLine($"Saved nutrition record for '{record.ProductName}'.");
        return SuccessExitCode;
    }

    private async Task<int> NutritionOcrAsync(string? imagePath)
    {
        await using var stream = OpenImageStream(imagePath, out var openError);
        if (openError is not null)
        {
            Error(openError);
            return ErrorExitCode;
        }

        var result = await _dependencies.OcrService.ExtractNutritionAsync(stream);
        if (!result.IsOk)
        {
            Error($"OCR error: {result.Error!.Description}");
            return ErrorExitCode;
        }

        var record = result.Ok!;

        // If the product is already trusted, auto-save without confirmation.
        var existing = _dependencies.NutritionClient.Get(record.ProductName);
        if (existing.IsOk && existing.Ok!.IsTrusted)
        {
            var upsert = _dependencies.NutritionClient.Upsert(record with { IsTrusted = true });
            if (!upsert.IsOk)
            {
                Error($"Database error: {upsert.Error!.Message}");
                return ErrorExitCode;
            }

            _output.WriteLine($"Auto-saved trusted nutrition record for '{record.ProductName}'.");
            return SuccessExitCode;
        }

        // Confirmation loop: display table, ask to confirm or correct.
        while (true)
        {
            PrintNutritionTable(record);

            var answer = Prompt("Confirm? (y)es / (n)o / (a)lways trust: ");
            if (answer is null)
            {
                return SuccessExitCode;
            }

            var normalized = answer.Trim().ToLowerInvariant();
            switch (normalized)
            {
                case "y" or "yes":
                {
                    var upsert = _dependencies.NutritionClient.Upsert(record with { IsTrusted = false });
                    if (!upsert.IsOk)
                    {
                        Error($"Database error: {upsert.Error!.Message}");
                        return ErrorExitCode;
                    }
                    _output.WriteLine($"Saved nutrition record for '{record.ProductName}'.");
                    return SuccessExitCode;
                }
                case "a" or "always":
                {
                    var upsert = _dependencies.NutritionClient.Upsert(record with { IsTrusted = true });
                    if (!upsert.IsOk)
                    {
                        Error($"Database error: {upsert.Error!.Message}");
                        return ErrorExitCode;
                    }
                    _output.WriteLine($"Saved and trusted nutrition record for '{record.ProductName}'. Future scans will be auto-accepted.");
                    return SuccessExitCode;
                }
                case "n" or "no":
                    record = await PromptForCorrections(record);
                    break;
                default:
                    Error("Unrecognised choice. Nutrition record was not saved.");
                    return ErrorExitCode;
            }
        }
    }

    private void PrintNutritionTable(NutritionRecord record)
    {
        _output.WriteLine();
        _output.WriteLine("Identified nutritional values (per 100 g/ml):");
        _output.WriteLine($"  {"Product",-30}{"Energy (kcal)",14}{"Protein (g)",14}{"Fat (g)",14}{"Carbs (g)",14}{"Salt (g)",14}");
        _output.WriteLine($"  {"------",-30}{"------------",14}{"------------",14}{"----------",14}{"----------",14}{"----------",14}");
        _output.WriteLine($"  {record.ProductName,-30}{record.EnergyKcal,14}{record.ProteinGrams,14:0.##}{record.FatGrams,14:0.##}{record.CarbohydratesGrams,14:0.##}{record.SaltGrams,14:0.##}");
        _output.WriteLine();
    }

    private async Task<NutritionRecord> PromptForCorrections(NutritionRecord record)
    {
        _output.WriteLine();
        _output.WriteLine("What is wrong with the identified values?");
        _output.WriteLine("  1. Energy / Calories");
        _output.WriteLine("  2. Protein");
        _output.WriteLine("  3. Fat");
        _output.WriteLine("  4. Carbohydrates");
        _output.WriteLine("  5. Salt");
        _output.WriteLine("  6. Product name");
        _output.WriteLine("  7. All values");

        var choice = Prompt("Select field to correct (1-7): ");
        if (choice is null)
        {
            return record;
        }

        switch (choice.Trim())
        {
            case "1":
                record = await PromptForEnergy(record);
                break;
            case "2":
                record = await PromptForProtein(record);
                break;
            case "3":
                record = await PromptForFat(record);
                break;
            case "4":
                record = await PromptForCarbohydrates(record);
                break;
            case "5":
                record = await PromptForSalt(record);
                break;
            case "6":
                record = await PromptForProductName(record);
                break;
            case "7":
                record = await PromptForAllValues(record);
                break;
            default:
                Error("Unrecognised choice. No changes made.");
                break;
        }

        return record;
    }

    private async Task<NutritionRecord> PromptForEnergy(NutritionRecord record)
    {
        var energy = await PromptForEnergyValue($"Energy (kcal per 100 g/ml) [{record.EnergyKcal}]: ");
        if (energy is null) return record;
        return record with { EnergyKcal = energy.Value };
    }

    private async Task<NutritionRecord> PromptForProtein(NutritionRecord record)
    {
        return await PromptForDecimalField(record, "Protein (g per 100 g/ml)", r => r.ProteinGrams, (r, v) => r with { ProteinGrams = v });
    }

    private async Task<NutritionRecord> PromptForFat(NutritionRecord record)
    {
        return await PromptForDecimalField(record, "Fat (g per 100 g/ml)", r => r.FatGrams, (r, v) => r with { FatGrams = v });
    }

    private async Task<NutritionRecord> PromptForCarbohydrates(NutritionRecord record)
    {
        return await PromptForDecimalField(record, "Carbohydrates (g per 100 g/ml)", r => r.CarbohydratesGrams, (r, v) => r with { CarbohydratesGrams = v });
    }

    private async Task<NutritionRecord> PromptForSalt(NutritionRecord record)
    {
        return await PromptForDecimalField(record, "Salt (g per 100 g/ml)", r => r.SaltGrams, (r, v) => r with { SaltGrams = v });
    }

    private async Task<NutritionRecord> PromptForProductName(NutritionRecord record)
    {
        var name = await PromptForProductNameValue($"Product name [{record.ProductName}]: ");
        if (name is null) return record;
        return record with { ProductName = name };
    }

    private async Task<NutritionRecord> PromptForAllValues(NutritionRecord record)
    {
        var energy = await PromptForEnergyValue($"Energy (kcal per 100 g/ml) [{record.EnergyKcal}]: ");
        if (energy is null) return record;

        var protein = await PromptForDecimalValue($"Protein (g per 100 g/ml) [{record.ProteinGrams:0.##}]: ");
        if (protein is null) return record;

        var fat = await PromptForDecimalValue($"Fat (g per 100 g/ml) [{record.FatGrams:0.##}]: ");
        if (fat is null) return record;

        var carbs = await PromptForDecimalValue($"Carbohydrates (g per 100 g/ml) [{record.CarbohydratesGrams:0.##}]: ");
        if (carbs is null) return record;

        var salt = await PromptForDecimalValue($"Salt (g per 100 g/ml) [{record.SaltGrams:0.##}]: ");
        if (salt is null) return record;

        var name = await PromptForProductNameValue($"Product name [{record.ProductName}]: ");
        if (name is null) return record;

        return record with
        {
            EnergyKcal = energy.Value,
            ProteinGrams = protein.Value,
            FatGrams = fat.Value,
            CarbohydratesGrams = carbs.Value,
            SaltGrams = salt.Value,
            ProductName = name
        };
    }

    private async Task<NutritionRecord> PromptForDecimalField(NutritionRecord record, string label, Func<NutritionRecord, decimal> getter, Func<NutritionRecord, decimal, NutritionRecord> setter)
    {
        var text = Prompt($"{label} [{getter(record):0.##}]: ");
        if (text is null || string.IsNullOrWhiteSpace(text))
        {
            return record;
        }

        if (!TryParseDecimal(text.Trim(), out var value))
        {
            Error("Invalid value. Must be a non-negative number. No changes made.");
            return record;
        }

        return setter(record, value);
    }

    private async Task<int?> PromptForEnergyValue(string label)
    {
        var text = Prompt(label);
        if (text is null || string.IsNullOrWhiteSpace(text)) return null;

        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
        {
            Error("Invalid value. Energy must be a non-negative integer. No changes made.");
            return null;
        }

        return value;
    }

    private async Task<decimal?> PromptForDecimalValue(string label)
    {
        var text = Prompt(label);
        if (text is null || string.IsNullOrWhiteSpace(text)) return null;

        if (!TryParseDecimal(text.Trim(), out var value)) return null;

        return value;
    }

    private async Task<string?> PromptForProductNameValue(string label)
    {
        var text = Prompt(label);
        if (text is null || string.IsNullOrWhiteSpace(text)) return null;

        return text.Trim();
    }

    private static Stream OpenImageStream(string? imagePath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return new MemoryStream();
        }

        if (!File.Exists(imagePath))
        {
            error = $"Image not found: {imagePath}";
            return new MemoryStream();
        }

        return File.OpenRead(imagePath);
    }

    private Task<int> ExportCommandAsync(string[] args)
    {
        if (args.Length == 0)
        {
            Error("An export subcommand is required. Usage: export <receipts|nutrition> [--output <path>]");
            return Task.FromResult(ErrorExitCode);
        }

        var subcommand = args[0].ToLowerInvariant();
        var parsed = ParsedArguments.Parse(args.Skip(1).ToArray());
        if (parsed.Error is not null)
        {
            Error(parsed.Error);
            return Task.FromResult(ErrorExitCode);
        }

        var outputPath = parsed.GetOption("output");

        Result<string, ExportError> result;
        switch (subcommand)
        {
            case "receipts":
                result = _dependencies.JsonExporter.ExportReceipts(outputPath);
                break;
            case "nutrition":
                result = _dependencies.JsonExporter.ExportNutrition(outputPath);
                break;
            default:
                Error($"Unrecognised export subcommand '{subcommand}'. Expected 'receipts' or 'nutrition'.");
                return Task.FromResult(ErrorExitCode);
        }

        if (!result.IsOk)
        {
            Error($"Export error: {result.Error!.Description}");
            return Task.FromResult(ErrorExitCode);
        }

        _output.WriteLine($"Exported {subcommand} to: {result.Ok}");
        return Task.FromResult(SuccessExitCode);
    }

    // ----- Interactive mode ---------------------------------------------------------

    private async Task<int> RunInteractiveAsync()
    {
        _output.WriteLine("Żabka Purchase Analyzer");
        _output.WriteLine();

        while (true)
        {
            PrintMenu();
            var choice = Prompt("Enter choice (1-8): ");
            if (choice is null)
            {
                return SuccessExitCode;
            }

            switch (choice.Trim())
            {
                case "1":
                    await SyncAsync();
                    break;
                case "2":
                    await RunInteractiveImportAsync();
                    break;
                case "3":
                    await RunInteractiveAnalyticsAsync();
                    break;
                case "4":
                    await ProductsCommandAsync(Array.Empty<string>(), top: true);
                    break;
                case "5":
                    await ProductsCommandAsync(Array.Empty<string>(), top: false);
                    break;
                case "6":
                    await RunInteractiveNutritionAsync();
                    break;
                case "7":
                    RunInteractiveExport();
                    break;
                case "8":
                    return SuccessExitCode;
                default:
                    Error("Unrecognised choice. Enter a number between 1 and 8.");
                    break;
            }

            _output.WriteLine();
        }
    }

    private void PrintMenu()
    {
        _output.WriteLine("What would you like to do?");
        _output.WriteLine("  1. Sync receipts from Żappka");
        _output.WriteLine("  2. Import receipt from file");
        _output.WriteLine("  3. View spend analytics");
        _output.WriteLine("  4. View top products");
        _output.WriteLine("  5. View least products");
        _output.WriteLine("  6. Manage nutrition data");
        _output.WriteLine("  7. Export data");
        _output.WriteLine("  8. Exit");
    }

    private async Task RunInteractiveImportAsync()
    {
        var path = Prompt("File path: ");
        if (!string.IsNullOrWhiteSpace(path))
        {
            await ImportCommandAsync(new[] { path });
        }
    }

    private async Task RunInteractiveAnalyticsAsync()
    {
        var period = Prompt("Group by (month/week) [month]: ");
        var normalized = string.IsNullOrWhiteSpace(period) ? "month" : period.Trim().ToLowerInvariant();
        if (normalized is not ("month" or "week"))
        {
            Error("Invalid period. Expected 'month' or 'week'.");
            return;
        }

        await AnalyticsCommandAsync(new[] { "--period", normalized });
    }

    private async Task RunInteractiveNutritionAsync()
    {
        _output.WriteLine("  1. Add nutrition record");
        _output.WriteLine("  2. OCR nutrition table");
        var choice = Prompt("Enter choice (1-2): ");
        if (choice is null)
        {
            return;
        }

        switch (choice.Trim())
        {
            case "1":
                await NutritionAddAsync();
                break;
            case "2":
                var imagePath = Prompt("Image path (optional): ");
                await NutritionOcrAsync(string.IsNullOrWhiteSpace(imagePath) ? null : imagePath);
                break;
            default:
                Error("Unrecognised choice. Enter 1 or 2.");
                break;
        }
    }

    private void RunInteractiveExport()
    {
        _output.WriteLine("  1. Export receipts");
        _output.WriteLine("  2. Export nutrition");
        var choice = Prompt("Enter choice (1-2): ");
        if (choice is null)
        {
            return;
        }

        var subcommand = choice.Trim() switch
        {
            "1" => "receipts",
            "2" => "nutrition",
            _ => null,
        };

        if (subcommand is null)
        {
            Error("Unrecognised choice. Enter 1 or 2.");
            return;
        }

        var outputPath = Prompt("Output path (optional): ");
        var exportArgs = string.IsNullOrWhiteSpace(outputPath)
            ? new[] { subcommand }
            : new[] { subcommand, "--output", outputPath };

        ExportCommandAsync(exportArgs).GetAwaiter().GetResult();
    }

    // ----- Help ---------------------------------------------------------------------

    private void PrintHelp()
    {
        _output.WriteLine("Żabka Purchase Analyzer");
        _output.WriteLine();
        _output.WriteLine("Usage: zabka-analyzer [command] [options]");
        _output.WriteLine();
        _output.WriteLine("Commands:");
        _output.WriteLine("  sync                       Download new receipts from Żappka");
        _output.WriteLine("  import <file>              Import a single eParagon JSON file");
        _output.WriteLine("  analytics                  Show spend analytics");
        _output.WriteLine("    --period <month|week>    Group by month or week (default: month)");
        _output.WriteLine("    --from <yyyy-MM-dd>      Start date (inclusive)");
        _output.WriteLine("    --to <yyyy-MM-dd>        End date (inclusive)");
        _output.WriteLine("  top-products               Show most frequently purchased products");
        _output.WriteLine("    --limit <n>              Number of products to show (default: 10)");
        _output.WriteLine("  least-products             Show least frequently purchased products");
        _output.WriteLine("    --limit <n>              Number of products to show (default: 10)");
        _output.WriteLine("  nutrition                  Manage nutrition data");
        _output.WriteLine("    add                      Manually add a nutrition record");
        _output.WriteLine("    ocr [image]              Capture and OCR a nutrition table image");
        _output.WriteLine("  export                     Export data");
        _output.WriteLine("    receipts                 Export all receipts as JSON");
        _output.WriteLine("    nutrition                Export all nutrition records as JSON");
        _output.WriteLine("    --output <path>          Output file path");
        _output.WriteLine("  --help                     Show this help");
    }

    // ----- Helpers ------------------------------------------------------------------

    private string? Prompt(string label)
    {
        _output.Write(label);
        return _input.ReadLine();
    }

    private void Error(string message) => _output.WriteLine($"Error: {message}");

    private static string FormatPln(int grosz) => CurrencyFormatter.FormatPln(grosz);

    private static bool TryParseDecimal(string? value, out decimal result)
    {
        result = 0m;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim().Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out result) && result >= 0m;
    }

    private static bool TryParseDate(string? value, bool endOfDay, out DateTimeOffset? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
            !DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return false;
        }

        var local = DateTime.SpecifyKind(date.Date, DateTimeKind.Local);
        if (endOfDay)
        {
            local = local.AddDays(1).AddTicks(-1);
        }

        result = new DateTimeOffset(local);
        return true;
    }

    private enum ImportOutcome
    {
        Imported,
        Duplicate,
        Failed,
    }
}
