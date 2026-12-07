using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ZabkaPurchaseAnalyzer.Cli;

// Build configuration with explicit sources (order matters: later overrides earlier)
var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables(prefix: "ZABKA_")
    .Build();

// Register the analysis library services and the CLI dependency container
var services = new ServiceCollection();
services.AddZabkaCli(configuration);

using var serviceProvider = services.BuildServiceProvider();
var dependencies = serviceProvider.GetRequiredService<CliDependencies>();

var application = new CliApplication(dependencies, Console.Out, Console.In);
return await application.RunAsync(args);
