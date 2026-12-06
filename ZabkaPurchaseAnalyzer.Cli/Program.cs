using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ZabkaPurchaseAnalyzer.Core;

// Build configuration with explicit sources (order matters: later overrides earlier)
var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables(prefix: "ZABKA_")
    .Build();

// Create service collection
var services = new ServiceCollection();
services.AddDatabaseConfiguration(configuration);

// Build provider and test
var serviceProvider = services.BuildServiceProvider();
var optionsProvider = serviceProvider.GetRequiredService<IDatabaseOptionsProvider>();
var options = optionsProvider.GetOptions();

Console.WriteLine($"Database connection string: {options.ConnectionString}");
Console.WriteLine($"Database path: {ExtractDatabasePath(options.ConnectionString)}");

static string ExtractDatabasePath(string connectionString)
{
    // Extract the Data Source value from the connection string
    var parts = connectionString.Split(';');
    foreach (var part in parts)
    {
        if (part.Trim().StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase))
        {
            return part.Substring("Data Source=".Length).Trim();
        }
    }
    return "Unknown";
}

Console.WriteLine("Zabka Purchase Analyzer CLI");

// Exit cleanly
Environment.Exit(0);
