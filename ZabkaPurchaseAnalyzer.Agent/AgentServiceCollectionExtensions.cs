using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZabkaPurchaseAnalyzer.Core;
using ZabkaPurchaseAnalyzer.Core.Analytics;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Registers the Microsoft Agent Framework harness and the database-reading tools used by
/// the agent console application.
/// </summary>
public static class AgentServiceCollectionExtensions
{
    private const string AgentSectionName = "Agent";

    /// <summary>
    /// Adds the agent harness services to the service collection.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddZabkaAgent(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDatabaseConfiguration(configuration);
        services.AddLogging();

        var agentOptions = new AgentOptions();
        configuration.GetSection(AgentSectionName).Bind(agentOptions);
        services.AddSingleton(agentOptions);

        // Memory options bound from Agent:Memory section.
        var memoryOptions = new MemoryOptions();
        configuration.GetSection($"{AgentSectionName}:Memory").Bind(memoryOptions);
        services.AddSingleton(memoryOptions);

        // Memory store: SQLite-backed by default, in-memory fallback.
        services.AddSingleton<IMemoryStore>(sp =>
        {
            var options = sp.GetRequiredService<MemoryOptions>();
            if (string.Equals(options.StoreType, "ConversationHistory", StringComparison.OrdinalIgnoreCase))
            {
                var connectionString = ResolveConnectionString(sp);
                return new SqliteConversationMemoryStore(connectionString, options.DiskTable);
            }
            return new InMemoryConversationMemoryStore();
        });

        // Fact memory store: SQLite-backed by default, in-memory fallback.
        services.AddSingleton<IFactMemoryStore>(sp =>
        {
            var options = sp.GetRequiredService<MemoryOptions>();
            if (string.Equals(options.StoreType, "SemanticFact", StringComparison.OrdinalIgnoreCase))
            {
                var connectionString = ResolveConnectionString(sp);
                return new SqliteFactMemoryStore(connectionString, options.DiskTable);
            }
            return new InMemoryFactMemoryStore();
        });

        services.AddSingleton<IMemory, ConversationMemory>();
        services.AddSingleton<IFactMemory, FactMemory>();

        services.AddSingleton<IReceiptRepository>(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new ReceiptRepository(connectionString);
        });

        services.AddSingleton<ISpendAnalytics>(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new SpendAnalytics(connectionString);
        });

        services.AddSingleton<IProductFrequency>(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new ProductFrequency(connectionString);
        });

        services.AddSingleton<IPurchaseQueryService>(sp => new PurchaseQueryService(
            ResolveConnectionString(sp),
            sp.GetRequiredService<IReceiptRepository>(),
            sp.GetRequiredService<ISpendAnalytics>(),
            sp.GetRequiredService<IProductFrequency>()));

        services.AddSingleton(sp => new DatabaseTools(
            ResolveConnectionString(sp),
            sp.GetRequiredService<IReceiptRepository>(),
            sp.GetRequiredService<ISpendAnalytics>(),
            sp.GetRequiredService<IProductFrequency>()));

        services.AddSingleton<DateRangeToolGuidanceSkill>();
        services.AddSingleton<FactExtractionSkill>();
        services.AddSingleton<SkillRegistry>(sp => new SkillRegistry(
            sp.GetServices<ISkill>()));

        services.AddSingleton<IAIAgentFactory, AIAgentFactory>();

        services.AddSingleton(CreateDependencies);

        return services;
    }

    private static AgentDependencies CreateDependencies(IServiceProvider sp)
    {
        return new AgentDependencies
        {
            Options = sp.GetRequiredService<AgentOptions>(),
            ReceiptRepository = sp.GetRequiredService<IReceiptRepository>(),
            SpendAnalytics = sp.GetRequiredService<ISpendAnalytics>(),
            ProductFrequency = sp.GetRequiredService<IProductFrequency>(),
            PurchaseQueryService = sp.GetRequiredService<IPurchaseQueryService>(),
            Tools = sp.GetRequiredService<DatabaseTools>(),
            SkillRegistry = sp.GetRequiredService<SkillRegistry>(),
            AgentFactory = sp.GetRequiredService<IAIAgentFactory>(),
            Memory = sp.GetRequiredService<IMemory>(),
            FactMemory = sp.GetRequiredService<IFactMemory>(),
            FactExtractionSkill = sp.GetRequiredService<FactExtractionSkill>(),
        };
    }

    private static string ResolveConnectionString(IServiceProvider sp)
        => sp.GetRequiredService<IDatabaseOptionsProvider>().GetOptions().ConnectionString;

    private static void AddDatabaseConfiguration(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IDatabaseOptionsProvider, DatabaseOptionsProvider>();
    }
}
