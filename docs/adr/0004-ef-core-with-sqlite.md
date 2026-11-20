# ADR-0004: EF Core with SQLite

- **Status:** Accepted
- **Date:** 2026-11-19
- **Requirements:** REQ-001, QUAL-007

## Context

Run history, refinements (with hidden scenarios), findings and the audit log
need a store that needs no server on a Windows VM or a laptop.

## Decision

- EF Core 10 with SQLite, one file `factory.db` in `Factory:DataDirectory`.
- Lists of small value objects (chat messages, hidden scenarios, sub-tasks,
  token usage) are JSON columns (`OwnsMany(...).ToJson()`); string lists are
  primitive collections. Enums are stored as text.
- Migrations are committed under `src/Factory.Persistence/Migrations` and
  applied at startup. A test fails when the model has changes without a migration.
- Pages use `IDbContextFactory<FactoryDbContext>` (short-lived contexts, as
  recommended for Blazor Server).
- SQLite cannot order by `DateTimeOffset`; append-only tables are ordered by id.

## Alternatives

- SQL Server / LocalDB: a server to install and operate for a small, single-node tool.
- Plain JSON files: no queries, no migrations, harder concurrency.

## Consequences

One writer at a time is fine for one orchestrator. Moving to SQL Server later
means a provider switch and new migrations.
