using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ZabkaPurchaseAnalyzer.Agent;

// Build configuration with explicit sources (order matters: later overrides earlier).
// Provider/endpoint/api-key can be overridden via ZABKA_AGENT__* environment variables.
var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables(prefix: "ZABKA_")
    .Build();

// Register the agent harness services.
var services = new ServiceCollection();
services.AddZabkaAgent(configuration);

using var serviceProvider = services.BuildServiceProvider();
var dependencies = serviceProvider.GetRequiredService<AgentDependencies>();

var application = new AgentApplication(dependencies, Console.Out, Console.In);
return await application.RunAsync(args);
