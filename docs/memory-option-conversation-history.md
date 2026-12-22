# Memory Option A — Conversation History Memory

This design document outlines **Option A** for adding memory to the Żabka Purchase Analyzer agent: persisting raw conversation turns (user / assistant / tool messages) to disk, while keeping a session-scoped in-memory cache so the agent does not read from disk on every turn.

## 1. Overview

Conversation history memory retains the last N turns of dialogue across queries in the interactive REPL. When a user asks a follow-up question (e.g. "what about last week?" after asking about this month), the agent can reference earlier turns instead of treating every query as isolated.

Memory is **session-scoped**: each interactive session gets a stable session ID, and turns are keyed by that ID so concurrent or sequential sessions do not bleed into each other.

## 2. Disk Persistence

### Storage location
The agent already uses a local SQLite database (`zabka.db`, configurable via `Database:ConnectionString`). Conversation history is stored in a new table `agent_conversation_history` inside the same SQLite database. No new database file is required.

### Schema

```sql
CREATE TABLE IF NOT EXISTS agent_conversation_history (
    id             INTEGER PRIMARY KEY AUTOINCREMENT,
    session_id     TEXT NOT NULL,
    turn_index     INTEGER NOT NULL,
    role           TEXT NOT NULL,          -- 'user' | 'assistant' | 'tool'
    content        TEXT NOT NULL,
    created_at     TEXT NOT NULL           -- ISO 8601 UTC timestamp
);

CREATE INDEX IF NOT EXISTS idx_agent_conversation_history_session
    ON agent_conversation_history(session_id, turn_index);
```

Alternative: if SQLite is unavailable, a JSONL file under `memory/<session_id>.jsonl` can be used as a fallback store.

### Write path
After each agent turn completes:
1. Append the user turn and assistant turn (and any tool-call/tool-result turns) to the in-session cache.
2. Persist the same entries to the `agent_conversation_history` table on disk.

### Read path
When a session starts (or on first access of a session ID):
1. Check the in-memory cache for the session.
2. If cache miss, load the most recent `MaxTurns` entries from disk ordered by `turn_index` ascending.
3. Populate the cache from disk.

Subsequent reads within the session hit the warm cache only — no disk I/O on the hot path.
## 3. In-Session Cache

### Structure
- `ConcurrentDictionary<string, List<MemoryEntry>>` keyed by `session_id`.
- `MemoryEntry` record: `{ Role, Content, Timestamp }`.

### Behavior
- **Lazy warm-up**: on first `GetHistoryAsync(sessionId)`, if the cache does not contain the session, load from disk and populate the cache.
- **Read-through**: all subsequent reads return from cache.
- **Write-through**: all appends update the cache first, then disk.
- **Bounded**: the cache (and the disk load) is capped at `MaxTurns` (default 20) most recent turns to prevent unbounded context growth.

### Cache invalidation
- `ClearAsync(sessionId)` removes the session from both cache and disk.
- On `ClearAsync`, subsequent `GetHistoryAsync` for that session returns an empty list and reloads from disk (which will be empty after the clear).

## 4. Configuration (`Agent:Memory`)

Bound from `appsettings.json` and overridable via `ZABKA_AGENT__MEMORY__*` environment variables.

| Property | Default | Description |
|---|---|---|
| `Enabled` | `true` | Whether conversation history memory is active. |
| `MaxTurns` | `20` | Maximum number of recent turns to keep in memory and inject into the agent context. |
| `StoreType` | `ConversationHistory` | Selects this option. |
| `DiskTable` | `agent_conversation_history` | SQLite table name used for persistence. |
| `DiskPath` | *(empty)* | Reserved for future file-based store fallback. |

## 5. Integration with the Agent

1. `IMemoryStore` abstraction is implemented by `SqliteConversationMemoryStore` (and `InMemoryConversationMemoryStore` for tests/dev).
2. `IMemory` service loads recent history for the current session and injects it into the agent's system instructions (or session history, depending on the `Microsoft.Agents.AI` API capabilities).
3. `AgentApplication` reuses a single stable session ID for the entire interactive loop instead of creating a fresh session per query, so memory carries over across turns.
4. `AIAgentFactory` accepts `IMemory`; when `CreateAgent(sessionId)` is called, it prepends the conversation history to the instructions so the model sees prior context.

## 6. Tradeoffs

| Pros | Cons |
|---|---|
| Simple to implement and reason about — raw dialogue, no extraction step. | Larger token footprint than fact memory (mitigated by `MaxTurns`). |
| Model sees the actual conversation, so pronoun resolution and references work naturally. | No summarization — old turns beyond `MaxTurns` are forgotten. |
| Disk reads happen only on session start; hot path is pure in-memory. | Requires stable session IDs across queries (change to `AgentApplication`). |

## 7. Files

| File | Purpose |
|---|---|
| `IMemoryStore.cs` | Abstraction: `GetHistoryAsync`, `AppendAsync`, `ClearAsync`. |
| `MemoryEntry.cs` | Record for a single turn (`Role`, `Content`, `Timestamp`). |
| `IMemory.cs` | Higher-level service: load history for a session, record a turn. |
| `MemoryOptions.cs` | Strongly-typed config bound from `Agent:Memory`. |
| `InMemoryConversationMemoryStore.cs` | Zero-dependency in-memory implementation (lost on restart, used for tests). |
| `SqliteConversationMemoryStore.cs` | SQLite-backed implementation with in-session write-through cache. |
| `AgentOptions.cs` | Add `Memory` sub-section binding. |
| `AIAgentFactory.cs` | Accept `IMemory`, inject history into agent creation. |
| `AgentServiceCollectionExtensions.cs` | Register `IMemoryStore` + `IMemory` as singletons. |
| `AgentApplication.cs` | Reuse stable session ID across interactive loop. |
| `appsettings.json` | Add `Agent:Memory` section. |

## 8. Tests

- `InMemoryConversationMemoryStoreTests` — append/get/clear semantics, cache behavior.
- `SqliteConversationMemoryStoreTests` — persistence across store instances using a temp SQLite DB; disk round-trip; cache warm-up on first access.