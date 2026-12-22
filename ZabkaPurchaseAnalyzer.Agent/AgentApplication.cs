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
    private readonly FactExtractionSkill _factExtractionSkill;

    public AgentApplication(AgentDependencies dependencies, TextWriter output, TextReader input)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(input);

        _dependencies = dependencies;
        _output = output;
        _input = input;
        _factExtractionSkill = dependencies.FactExtractionSkill;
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
        // Stable session ID for the entire interactive loop so conversation memory carries over across queries.
        var sessionId = Guid.NewGuid().ToString();

        _output.WriteLine("Żabka Purchase Analyzer — Agent Harness");
        _output.WriteLine($"Provider: {_dependencies.Options.Provider} | Model: {_dependencies.Options.Model}");
        _output.WriteLine($"Session: {sessionId}");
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
                // Record the user turn so it becomes part of conversation memory.
                if (_dependencies.Memory.Enabled)
                {
                    await _dependencies.Memory.RecordUserTurnAsync(sessionId, line);
                }

                // Extract facts from the user query for fact memory (Option B).
                if (_dependencies.FactMemory.Enabled)
                {
                    var turnIndex = 0; // Simplified: could track a running counter
                    var extractedFacts = _factExtractionSkill.ExtractFacts(line);
                    foreach (var (factKey, factValue) in extractedFacts)
                    {
                        await _dependencies.FactMemory.RecordFactAsync(
                            sessionId, factKey, factValue, confidence: 0.8, sourceTurn: turnIndex);
                    }
                }

                // Create a fresh agent per query so skills are loaded progressively
                // based on the query content (progressive disclosure). The stable
                // session ID lets memory carry over across queries.
                var agent = _dependencies.AgentFactory.CreateAgent(line, sessionId);
                var session = await agent.CreateSessionAsync(CancellationToken.None);
                var response = await agent.RunAsync(line, session, new AgentRunOptions(), CancellationToken.None);
                var responseText = response?.Text ?? "(no response)";
                _output.WriteLine(responseText);

                // Record the assistant turn so future queries can reference it.
                if (_dependencies.Memory.Enabled && response is not null && !string.IsNullOrEmpty(response.Text))
                {
                    await _dependencies.Memory.RecordAssistantTurnAsync(sessionId, response.Text);
                }
            }
            catch (Exception ex)
            {
                _output.WriteLine($"Error: {ex.Message}");
            }

            _output.WriteLine();
        }
    }

    private async Task<int> RunQueryAsync(AIAgent agent, string query)
    {
        var session = await agent.CreateSessionAsync(CancellationToken.None);
        var response = await agent.RunAsync(query, session, new AgentRunOptions(), CancellationToken.None);
        _output.WriteLine(response?.Text ?? "(no response)");
        return SuccessExitCode;
    }
}
