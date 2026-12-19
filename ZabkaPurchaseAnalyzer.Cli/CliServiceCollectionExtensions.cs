namespace ZabkaPurchaseAnalyzer.Cli;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.AI;
using System.ClientModel;
using OpenAI;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;
using ZabkaPurchaseAnalyzer.Core.Archiving;
using ZabkaPurchaseAnalyzer.Core.Database;
using ZabkaPurchaseAnalyzer.Core.Export;
using ZabkaPurchaseAnalyzer.Core.Nutrition;
using ZabkaPurchaseAnalyzer.Core.Parsing;
using ZabkaPurchaseAnalyzer.Core.Scraping;

/// <summary>
/// Registers the analysis library services used by the CLI application.
/// </summary>
public static class CliServiceCollectionExtensions
{
    private const string ArchiveSectionName = "Archive";
    private const string ArchiveFolderKey = "FolderPath";
    private const string DefaultArchiveFolderName = "archive";

    /// <summary>
    /// Adds the analysis library services and the CLI dependency container to the service collection.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddZabkaCli(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDatabaseConfiguration(configuration);
        services.AddSingleton<IDbInitializer, DbInitializer>();

        var archiveFolder = ResolveArchiveFolder(configuration);
        services.AddSingleton<IReceiptArchiver>(_ => new ReceiptArchiver(archiveFolder));

        services.AddSingleton<IReceiptParser, ReceiptParser>();

        services.AddSingleton(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new ReceiptRepository(connectionString);
        });
        services.AddSingleton<IReceiptRepository>(sp => sp.GetRequiredService<ReceiptRepository>());

        services.AddSingleton(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new NutritionRepository(connectionString);
        });
        services.AddSingleton<INutritionRepository>(sp => sp.GetRequiredService<NutritionRepository>());
        services.AddSingleton<INutritionClient, LocalNutritionClient>();

        var ocrOptions = new OcrOptions();
        configuration.GetSection("Ocr").Bind(ocrOptions);
        services.AddSingleton(ocrOptions);

        services.AddSingleton<IOcrService>(sp =>
        {
            return ocrOptions.Provider switch
            {
                "ai" => new AiOcrService(CreateAiChatClient(ocrOptions.Ai), ocrOptions.Ai),
                "tesseract" => new TesseractOcrService(ocrOptions.Tesseract),
                _ => new NullOcrService()
            };
        });

        services.AddSingleton(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new SpendAnalytics(connectionString);
        });
        services.AddSingleton<ISpendAnalytics>(sp => sp.GetRequiredService<SpendAnalytics>());

        services.AddSingleton(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new ProductFrequency(connectionString);
        });
        services.AddSingleton<IProductFrequency>(sp => sp.GetRequiredService<ProductFrequency>());

        services.AddSingleton<IJsonExporter, JsonExporter>();

        services.AddSingleton(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new ScraperStateStore(connectionString);
        });
        services.AddSingleton<IScraperStateStore>(sp => sp.GetRequiredService<ScraperStateStore>());
        services.AddSingleton<IScraper, NullScraper>();

        services.AddSingleton(CreateDependencies);

        return services;
    }

    private static IChatClient CreateAiChatClient(AiOcrOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var credential = new ApiKeyCredential(options.ApiKey ?? string.Empty);
        var clientOptions = new OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(options.Endpoint))
        {
            clientOptions.Endpoint = new Uri(options.Endpoint);
        }

        return new OpenAIClient(credential, clientOptions)
            .GetChatClient(options.Model ?? "gpt-4o-mini")
            .AsIChatClient();
    }

    private static CliDependencies CreateDependencies(IServiceProvider sp)
    {
        return new CliDependencies
        {
            ConnectionString = ResolveConnectionString(sp),
            DbInitializer = sp.GetRequiredService<IDbInitializer>(),
            Parser = sp.GetRequiredService<IReceiptParser>(),
            Archiver = sp.GetRequiredService<IReceiptArchiver>(),
            ReceiptRepository = sp.GetRequiredService<IReceiptRepository>(),
            NutritionClient = sp.GetRequiredService<INutritionClient>(),
            OcrService = sp.GetRequiredService<IOcrService>(),
            SpendAnalytics = sp.GetRequiredService<ISpendAnalytics>(),
            ProductFrequency = sp.GetRequiredService<IProductFrequency>(),
            JsonExporter = sp.GetRequiredService<IJsonExporter>(),
            Scraper = sp.GetRequiredService<IScraper>(),
        };
    }

    private static string ResolveConnectionString(IServiceProvider sp)
        => sp.GetRequiredService<IDatabaseOptionsProvider>().GetOptions().ConnectionString;

    private static string ResolveArchiveFolder(IConfiguration configuration)
    {
        var configured = configuration.GetSection(ArchiveSectionName)[ArchiveFolderKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        return Path.Combine(Directory.GetCurrentDirectory(), DefaultArchiveFolderName);
    }
}
