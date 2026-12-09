# ADR-0003: Demo mode with in-memory fakes and a FakeExecutor

- **Status:** Accepted; "`Production` mode fails at startup" is superseded by ADR-0033
- **Date:** 2026-11-19
- **Requirements:** REQ-001, QUAL-003, QUAL-007

## Context

Everything must run on a laptop without customer systems. agent-pipeline
simulated every tool in the browser and on a Cloudflare Durable Object; that
runtime stays behind.

## Decision

- `Factory:Mode` selects the wiring in `FactoryServiceCollectionExtensions`.
  `Demo` (default) registers `InMemoryJira`, `InMemoryBitbucket`,
  `InMemoryTeamCity` (seeded from `DemoData`), the `FakeExecutor` and a demo
  authentication handler that signs in `Factory:DemoUser`.
- The fakes are singletons, thread-safe, and deterministic (no randomness,
  commit ids are hashes of their content, builds only advance when a test or
  the demo moves them).
- The FakeExecutor returns canned patches stored as embedded `.diff` files,
  generated against `samples/demo-repo`; a test checks that each applies.
- Until the real connectors (milestone 2) and Windows authentication
  (milestone 9) exist, `Production` mode fails at startup with a clear message
  instead of half-working.

## Alternatives

- WireMock-style HTTP fakes: closer to the wire, but slower to read and change
  for workshop participants; contract tests against recorded responses
  (milestone 2) cover the wire format instead.
- Database-backed fakes: state would survive restarts but mix fake external
  state with the orchestrator's own data.

## Consequences

Fake state resets on restart; the factory database (runs, refinements, audit)
does not. Ticket snapshots are re-synced at every start.
