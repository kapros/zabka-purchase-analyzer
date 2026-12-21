using Microsoft.Agents.AI;
using ZabkaPurchaseAnalyzer.Core;

namespace ZabkaPurchaseAnalyzer.Agent;

/// <summary>
/// Runs the agent harness: either answers a single query passed on the command line, or
/// enters an interactive REPL loop when invoked without arguments.
/// </summary>
public sealed class AgentApplication
{
    private const int SuccessExitCode = 0;
    private const int ErrorExitCode = 1;

    private readonly AgentDependencies _dependencies;
    private readonly TextWriter _output;
    private readonly TextReader _input;

    public AgentApplication(AgentDependencies dependencies, TextWriter output, TextReader input)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);

        _dependencies = dependencies;
        _output = output;
        _input = input;
    }

    public async Task<int> RunAsync(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length > 0)
        {
            var query = string.Join(" ", args);
            var agent = _dependencies.AgentFactory.CreateAgent(query);
            return await RunQueryAsync(agent, query);
        }

        return await RunInteractiveAsync();
    }

    private async Task<int> RunInteractiveAsync()
    {
        _output.WriteLine("Żabka Purchase Analyzer — Agent Harness");
        _output.WriteLine($"Provider: {_dependencies.Options.Provider} | Model: {_dependencies.Options.Model}");
        _output.WriteLine("Type a question about your purchases (e.g. 'what is my total spend?').");
        _output.WriteLine("Type 'exit' or 'quit' to leave.");
        _output.WriteLine();

        while (true)
        {
            _output.Write("> ");
            var line = _input.ReadLine();
            if (line is null)
            {
                _output.WriteLine();
                return SuccessExitCode;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (line is "exit" or "quit" or "q")
            {
                return SuccessExitCode;
            }

            _output.WriteLine();
            try
            {
                // Create a fresh agent per query so skills are loaded progressively
                // based on the query content (progressive disclosure).
                var agent = _dependencies.AgentFactory.CreateAgent(line);
                var session = await agent.CreateSessionAsync(CancellationToken.None);
                await RunQueryAsync(agent, line, session);
            }
            catch (Exception ex)
            {
                _output.WriteLine($"Error: {ex.Message}");
            }

            _output.WriteLine();
        }
    }

    private async Task<int> RunQueryAsync(AIAgent agent, string query, AgentSession? session = null)
    {
        var runSession = session ?? await agent.CreateSessionAsync(CancellationToken.None);
        var response = await agent.RunAsync(query, runSession, new AgentRunOptions(), CancellationToken.None);
        _output.WriteLine(response?.Text ?? "(no response)");
        return SuccessExitCode;
    }
}
