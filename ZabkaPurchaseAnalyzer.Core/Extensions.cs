using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ZabkaPurchaseAnalyzer.Core;

/// <summary>
/// Extension methods for configuring the Zabka Purchase Analyzer services.
/// </summary>
public static class Extensions
{
    /// <summary>
    /// Adds database configuration services to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The <see cref="IServiceCollection"/> so that additional calls can be chained.</returns>
    public static IServiceCollection AddDatabaseConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IDatabaseOptionsProvider>(_ => new DatabaseOptionsProvider(configuration));

        return services;
    }
}
