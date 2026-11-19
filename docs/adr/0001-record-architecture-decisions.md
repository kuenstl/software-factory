# ADR-0001: Record architecture decisions

- **Status:** Accepted
- **Date:** 2026-11-19
- **Requirements:** QUAL-008

## Context

The framework is a reusable workshop asset that several people and agents will
extend. Decisions and their alternatives must survive the chat they were made in.

## Decision

Significant decisions are written as numbered ADRs in `docs/adr/`, from
[template.md](template.md), and listed in [README.md](README.md). An accepted
ADR's decision is never edited; a new ADR supersedes it. When unsure, prefer
the simpler option, record it with the alternative, and continue.

## Alternatives

A single `docs/decisions.md` (suggested in the brief): harder to supersede one
decision and to link to it.

## Consequences

`DocumentationTests` checks that every ADR file is in the index with the same status.
