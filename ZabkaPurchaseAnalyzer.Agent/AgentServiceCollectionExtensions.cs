using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZabkaPurchaseAnalyzer.Core;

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

        services.AddSingleton<IReceiptRepository>(sp =>
        {
            var connectionString = ResolveConnectionString(sp);
            return new ReceiptRepository(connectionString);
        });

        services.AddSingleton<DatabaseTools>();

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
            Tools = sp.GetRequiredService<DatabaseTools>(),
            AgentFactory = sp.GetRequiredService<IAIAgentFactory>(),
        };
    }

    private static string ResolveConnectionString(IServiceProvider sp)
        => sp.GetRequiredService<IDatabaseOptionsProvider>().GetOptions().ConnectionString;

    private static void AddDatabaseConfiguration(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IDatabaseOptionsProvider, DatabaseOptionsProvider>();
    }
}
