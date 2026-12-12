# ADR-4sb2: Solution file in the slnx format

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** QUAL-011

## Context

`SoftwareFactory.sln` is the legacy, GUID-heavy solution format that merges badly. The .NET 10 SDK writes and reads the XML-based `.slnx` format by default. Earlier ADRs (ADR-0024, ADR-0029) name `SoftwareFactory.sln` in their commands.

## Decision

The solution file is `SoftwareFactory.slnx`, migrated with `dotnet sln migrate`. The `.sln` is removed. Commands, CI, the test helper that finds the repository root, and the docs use the new name. The demo repository keeps its own `Acme.Thermostat.sln`.

## Alternatives

Keep both files: two files to keep in sync, no gain.

## Consequences

Small, readable diffs when projects change. Needs .NET SDK 9.0.200 or newer (global.json already pins 10). Where ADR-0024 and ADR-0029 say `SoftwareFactory.sln`, read `SoftwareFactory.slnx`.
