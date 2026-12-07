# ADR-0006: .NET 10 LTS, Blazor interactive server, pinned packages

- **Status:** Accepted; the Blazor UI is superseded by ADR-0019
- **Date:** 2026-11-19
- **Requirements:** QUAL-009

## Context

The brief asks for the current .NET LTS, ASP.NET Core and Blazor with
interactive server rendering, and pinned versions. .NET 11 exists but is an
STS release.

## Decision

- `net10.0`, SDK pinned by `global.json` (10.0.100, roll forward to the latest feature band).
- Blazor Web App with global interactive server rendering, no CSS framework
  (one `app.css`).
- Central package management: every version is pinned in `Directory.Packages.props`;
  EF Core and ASP.NET Core packages on the 10.0.x line. `dotnet-ef` is a local
  tool (`dotnet-tools.json`).
- Warnings are errors.

## Alternatives

.NET 11 (STS, shorter support); Blazor WebAssembly (tokens must stay on the server anyway).

## Consequences

Upgrades are one-line changes in `Directory.Packages.props`.
