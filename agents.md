# Agents

This document describes the AI agents used in the **zabka-purchase-analyzer** project.

## Overview

The project includes an AI agent that acts as a conversational interface for querying Żabka purchase data stored in a local SQLite database. The agent can answer questions about receipts, spending habits, and product preferences using natural language.

## Agent Configuration

The agent is configured through the `Agent` section in `appsettings.json` or via `ZABKA_AGENT*` environment variables. The configuration is defined in `ZabkaPurchaseAnalyzer.Agent/AgentOptions.cs`.

### Agent Options

| Property | Default | Description |
|---|---|---|
| `Provider` | `OpenAI` | Chat client provider: `OpenAI`, `AzureOpenAI`, or `Ollama` |
| `Model` | `gpt-4o-mini` | Model identifier used by the provider |
| `Endpoint` | `https://api.openai.com/v1` | Provider endpoint URL |
| `ApiKey` | *(empty)* | API key for authentication. Empty for local providers like Ollama |
| `Instructions` | *(system prompt)* | System instructions given to the agent |
| `MaxIterations` | `10` | Maximum number of tool-calling iterations per request |

### System Instructions

The agent uses the following system prompt (from `AgentOptions.Instructions`):

> You are a helpful assistant for the Żabka Purchase Analyzer. You can read purchase data and analytics from the local SQLite database using the available tools. When calling date-range tools, period is mandatory and must be one of: day, days, week, weeks, month, months, or year. Always preserve the exact period unit and singular/plural form the user asks for (e.g., do not convert 5 days into 1 week, and do not convert yesterday/two days ago into days). Use singular (day, week, month, year) for a single specific period (count=0 for current such as today/this week/this month/this year; count=1 for yesterday/last week/last month/last year; count=2 for 2 days ago/2 weeks ago/2 months ago, etc.). Singular day fetches that exact day; singular week fetches Monday through Sunday of that week; singular month fetches that calendar month; singular year fetches that calendar year. Use plural (days, weeks, months) with count >= 1 for 'since' queries up to today (e.g., last 5 days -> period='days', count=5; last 10 days -> period='days', count=10; last 2 weeks -> period='weeks', count=2). Plural weeks and months start from the Monday of the week count weeks/months ago through today.

## Available Tools

The agent has access to the following AI tools (defined in `AIAgentFactory.CreateTools`):

### 1. `get_receipts_by_date_range`

Gets receipts for a specified time period.

- **Period**: Mandatory. Must be one of: `day`, `days`, `week`, `weeks`, `month`, `months`, `year`
- **Singular forms** (`day`, `week`, `month`, `year`): Return only that specific period
  - `day`: Fetches that exact day
  - `week`: Fetches Monday through Sunday of that week
  - `month`: Fetches that calendar month
  - `year`: Fetches that calendar year
- **Plural forms** (`days`, `weeks`, `months`): Return from count periods ago through today
  - `days` with count N: Searches from N days ago through today (without snapping to Monday)
  - `weeks` with count N: Starts from Monday of the week N weeks ago through today
  - `months` with count N: Starts from Monday of the month N months ago through today

### 2. `get_total_spend_by_date_range`

Gets total spend for a specified time period using spend analytics.

- Same period rules as `get_receipts_by_date_range`

### 3. `get_most_purchased_by_date_range`

Gets the most frequently purchased products for a specified time period.

- Same period rules as `get_receipts_by_date_range`

### 4. `get_database_schema`

Gets the schema of the SQLite database containing purchase data.

- Returns the complete database schema including all table definitions (receipts, line_items, discounts, nutrition_records, scraper_state)
- Use this tool to understand the available tables and columns before making queries

### 5. `execute_query`

Executes an arbitrary SQL query against the SQLite database and returns results as a JSON array of objects.

- Each object in the array represents a row with column names as keys
- Use this tool for ad-hoc queries not covered by the specialized tools
- The query parameter is mandatory and should be a valid SQL SELECT statement
- Results are returned as JSON strings that the agent can interpret and present to the user

## Agent Usage

The agent is created by `AIAgentFactory.CreateAgent()` and uses the chat client specified in the configuration (OpenAI, AzureOpenAI, or Ollama).

### Creating the Agent

```csharp
var agent = AIAgentFactory.CreateAgent();
```

### Example Queries

- "What receipts did I buy last week?"
- "How much did I spend in December?"
- "What are the most purchased items this month?"
- "Show me my receipts from the last 5 days"

## Provider Support

The agent factory currently supports three providers:

1. **OpenAI** - Requires `ApiKey` and can set `Endpoint` and `Model`
2. **AzureOpenAI** - Not yet fully wired up (see `AIAgentFactory.cs` for notes)
3. **Ollama** - Requires `Endpoint` (e.g., `http://localhost:11434`) and `Model`

To use a different provider, add the corresponding Microsoft.Extensions.AI provider package and update the `BuildChatClient` method in `AIAgentFactory.cs`.

## Development

### Adding New Tools

To add new tools for the agent:

1. Add a new method to `DatabaseTools` class with the `[AITool]` attribute pattern
2. Create the AI tool definition in `AIAgentFactory.CreateTools()` using `AIFunctionFactory.Create()`
3. Register the tool service in `AgentServiceCollectionExtensions.AddZubkaAgent()`

### Configuration

Update `ZabkaPurchaseAnalyzer.Agent/appsettings.json` to modify agent settings:

```json
{
  "Agent": {
    "Provider": "OpenAI",
    "Model": "gpt-4o-mini",
    "Endpoint": "https://api.openai.com/v1",
    "ApiKey": "<your-api-key>",
    "Instructions": "Your custom system prompt here",
    "MaxIterations": 10
  }
}
```

Or set environment variables: `ZABKA_AGENT__Provider`, `ZABKA_AGENT__Model`, etc.