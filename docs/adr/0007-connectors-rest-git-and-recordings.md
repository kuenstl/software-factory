# ADR-0007: Connectors over plain HttpClient, pushes with git, recordings from vendor docs

- **Status:** Accepted
- **Date:** 2026-11-19
- **Requirements:** REQ-015, QUAL-001, QUAL-005, QUAL-010

## Context

Milestone 2 needs real Jira DC, Bitbucket DC and TeamCity clients behind the
ports, tests per call, and nothing that weakens the token rules. No customer
system is reachable while the framework is built. Bitbucket's REST API has no
call that creates a commit from a patch.

## Decision

- **Plain `HttpClient` per system**, typed clients registered with
  `IHttpClientFactory`, small private DTO records with only the fields read,
  `System.Text.Json`. No vendor SDK.
- **Tokens through a `DelegatingHandler`** (`BearerTokenHandler`) that asks
  `ISecretProvider` per request. Clients never see the token; options hold only
  the secret's name. All three systems document bearer tokens.
- **Pushing uses the git CLI** (`GitCliPusher` behind `IGitPusher`) with the
  token in `GIT_CONFIG_*` environment variables as `http.extraHeader`, and
  `--force-with-lease=<ref>:` so an existing branch is refused. The VM needs git.
- **Not found** is `null` for single-item reads and `KeyNotFoundException`
  elsewhere, identical in fakes and clients; everything else is `ConnectorException`.
- **Tests:** abstract contract classes per port, run against the fakes; one
  recorded-response test per client call, replaying JSON built from the
  vendors' OpenAPI specs and examples (`tests/Factory.Tests/Connectors/Recorded/`)
  through the real `BearerTokenHandler`.

## Alternatives

- Atlassian/JetBrains client libraries: none official for .NET that cover DC;
  third-party ones add surface participants have to learn.
- LibGit2Sharp for pushing: a native dependency on the Windows VM and its own
  credential plumbing; the git CLI is already there and documented by Bitbucket.
- Creating the commit through Bitbucket's file-edit REST endpoint: one commit
  per file, no patch semantics.
- An HTTP-level simulator so the clients can run the contract tests: that is a
  digital twin, out of scope by the brief.

## Consequences

The clients are as good as the documentation until the recordings are replaced
by real responses. Three details are marked `UNVERIFIED` (docs/api-notes.md).
