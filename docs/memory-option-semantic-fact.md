# Memory Option B — Semantic / Fact Memory

This design document outlines **Option B** for adding memory to the Żabka Purchase Analyzer agent: extracting and persisting structured facts (preferences, dietary restrictions, frequently bought products, nicknames, etc.) to disk, while keeping a session-scoped in-memory cache so the agent does not read from disk on every turn.

## 1. Overview

Semantic memory does not store raw chat turns. Instead, after each user turn, a lightweight extraction step (an LLM call or a dedicated skill) converts the conversation into key-value facts. These facts are stored to disk and injected into the agent's system instructions as a "known facts" block, so the model can reference user preferences without re-reading the full conversation history.

Memory is **session-scoped**: each interactive session gets a stable session ID, and facts are keyed by `(session_id, fact_key)`.

## 2. Disk Persistence

### Storage location
The agent already uses a local SQLite database (`zabka.db`, configurable via `Database:ConnectionString`). Semantic facts are stored in a new table `agent_facts` inside the same SQLite database. No new database file is required.

### Schema

```sql
CREATE TABLE IF NOT EXISTS agent_facts (
    session_id   TEXT NOT NULL,
    fact_key     TEXT NOT NULL,
    fact_value   TEXT NOT NULL,
    confidence   REAL NOT NULL DEFAULT 1.0,   -- 0.0 .. 1.0 extraction confidence
    source_turn  INTEGER NOT NULL,             -- turn index where the fact was observed
    updated_at   TEXT NOT NULL,                -- ISO 8601 UTC timestamp
    PRIMARY KEY (session_id, fact_key)
);

CREATE INDEX IF NOT EXISTS idx_agent_facts_session
    ON agent_facts(session_id);
```

Alternative: if SQLite is unavailable, a JSON file under `memory/<session_id>.json` can be used as a fallback store.

### Write path
After each agent turn completes:
1. Run fact extraction over the new user/assistant turns (via a skill or LLM prompt).
2. For each extracted fact: upsert into the in-session cache keyed by `fact_key` within the session (last-write-wins, highest confidence wins on ties).
3. Persist the same upsert to the `agent_facts` table on disk.

### Read path
When a session starts (or on first access of a session ID):
1. Check the in-memory cache for the session.
2. If cache miss, load all facts for the session from disk ordered by `updated_at`.
3. Populate the cache from disk.
## 3. In-Session Cache

### Structure
- `ConcurrentDictionary<string, Dictionary<string, FactEntry>>` keyed by `session_id`, then `fact_key`.
- `FactEntry` record: `{ FactKey, FactValue, Confidence, SourceTurn, UpdatedAt }`.

### Behavior
- **Lazy warm-up**: on first `GetFactsAsync(sessionId)`, if the cache does not contain the session, load from disk and populate the cache.
- **Read-through**: all subsequent reads return from cache.
- **Write-through**: all upserts update the cache first, then disk.
- **Bounded**: the cache is capped at `MaxFacts` (default 100) most recently updated facts to prevent unbounded growth.

### Cache invalidation
- `ClearAsync(sessionId)` removes the session from both cache and disk.
- On `ClearAsync`, subsequent `GetFactsAsync` for that session returns an empty dictionary and reloads from disk (empty after the clear).
- Individual facts can be removed via `RemoveFactAsync(sessionId, factKey)`.

## 4. Configuration (`Agent:Memory`)

Bound from `appsettings.json` and overridable via `ZABKA_AGENT__MEMORY__*` environment variables.

| Property | Default | Description |
|---|---|---|
| `Enabled` | `true` | Whether semantic fact memory is active. |
| `MaxFacts` | `100` | Maximum number of facts to keep per session. |
| `StoreType` | `SemanticFact` | Selects this option. |
| `DiskTable` | `agent_facts` | SQLite table name used for persistence. |
| `DiskPath` | *(empty)* | Reserved for future file-based store fallback. |
| `ExtractionEnabled` | `true` | Whether to run fact extraction after each turn. |

## 5. Integration with the Agent

1. `IMemoryStore` abstraction is implemented by `SqliteSemanticMemoryStore` (and `InMemorySemanticMemoryStore` for tests/dev).
2. `IMemory` service loads facts for the current session and formats them into a "Known facts" block injected into the agent's system instructions.
3. A `FactExtractionSkill` (or post-turn hook) runs after each assistant response to propose new facts from the latest turns.
4. `AgentApplication` reuses a single stable session ID for the entire interactive loop instead of creating a fresh session per query, so facts carry over across turns.
5. `AIAgentFactory` accepts `IMemory`; when `CreateAgent(sessionId)` is called, it prepends the known-facts block to the instructions so the model sees learned preferences.

## 6. Tradeoffs

| Pros | Cons |
|---|---|
| Compact context — facts are far smaller than full conversation history. | Requires an extraction step (skill or LLM call) to convert raw turns into facts. |
| Facts persist meaningfully across sessions (e.g. "user is vegetarian" survives restarts). | Risk of stale or contradictory facts (mitigated by confidence scoring + last-write-wins upsert). |
| Disk reads happen only on session start; hot path is pure in-memory. | Loss of conversational nuance — pronouns and references to earlier turns may not resolve without history. |

## 7. Files

| File | Purpose |
|---|---|
| `IMemoryStore.cs` | Abstraction: `GetFactsAsync`, `UpsertFactAsync`, `RemoveFactAsync`, `ClearAsync`. |
| `FactEntry.cs` | Record for a single fact (`FactKey`, `FactValue`, `Confidence`, `SourceTurn`, `UpdatedAt`). |
| `IMemory.cs` | Higher-level service: load facts for a session, record/upsert a fact, format facts block. |
| `MemoryOptions.cs` | Strongly-typed config bound from `Agent:Memory`. |
| `InMemorySemanticMemoryStore.cs` | Zero-dependency in-memory implementation (lost on restart, used for tests). |
| `SqliteSemanticMemoryStore.cs` | SQLite-backed implementation with in-session write-through cache. |
| `FactExtractionSkill.cs` | Optional skill that proposes facts from conversation turns. |
| `AgentOptions.cs` | Add `Memory` sub-section binding. |
| `AIAgentFactory.cs` | Accept `IMemory`, inject facts block into agent creation. |
| `AgentServiceCollectionExtensions.cs` | Register `IMemoryStore` + `IMemory` as singletons. |
| `AgentApplication.cs` | Reuse stable session ID across interactive loop. |
| `appsettings.json` | Add `Agent:Memory` section. |

## 8. Tests

- `InMemorySemanticMemoryStoreTests` — upsert/get/remove/clear semantics, cache behavior, confidence-based merge.
- `SqliteSemanticMemoryStoreTests` — persistence across store instances using a temp SQLite DB; disk round-trip; cache warm-up on first access.
- `FactExtractionSkillTests` — (optional) verify fact extraction produces expected key-value pairs from sample turns.