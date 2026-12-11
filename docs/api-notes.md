# API notes

What was verified about each external API, where, and when. Code that relies
on anything not confirmed here is marked `// UNVERIFIED:` (AGENTS.md rule 2).
Verified on 2026-11-19 by reading the vendors' published documentation; no
customer system was reachable, so nothing here was tried against a live server.

One file per system or package under [api-notes/](api-notes/), each with its own sources.
Add a new file for a new API instead of appending to an existing one: two branches then
do not edit the same lines. The list below is generated from the files' headings
(`node tools/docs/docs.mjs generate`, ADR-0058).

<!-- BEGIN generated: apiNotes (node tools/docs/docs.mjs generate) -->
| Notes | File |
| --- | --- |
| Anthropic C# SDK (Claude executor, ADR-0039) | [anthropic-sdk.md](api-notes/anthropic-sdk.md) |
| ASP.NET Core hosting of the web UI (ADR-0028) | [aspnet-web-ui-hosting.md](api-notes/aspnet-web-ui-hosting.md) |
| Bitbucket Data Center — REST API 1.0 (`/rest/api/latest`, `BitbucketClient`) | [bitbucket.md](api-notes/bitbucket.md) |
| Common behaviour (all clients) | [common-behaviour.md](api-notes/common-behaviour.md) |
| Copilot CLI (milestone 8, BuildAgentExecutor) | [copilot-cli.md](api-notes/copilot-cli.md) |
| GitHub Copilot SDK (milestone 4) | [copilot-sdk.md](api-notes/copilot-sdk.md) |
| coverlet.collector (coverage gate, ADR-0029) | [coverlet.md](api-notes/coverlet.md) |
| Git isolation (ADR-0018) | [git-isolation.md](api-notes/git-isolation.md) |
| GitHub Actions — REST API (`GitHubActionsClient`, REQ-033) | [github-actions.md](api-notes/github-actions.md) |
| GitHub — REST API (`GitHubClient`, REQ-032) | [github.md](api-notes/github.md) |
| Jira Data Center — REST API 2 (`JiraClient`) | [jira.md](api-notes/jira.md) |
| PDF and Word text (REQ-037, ADR-0046) | [pdf-and-word-text.md](api-notes/pdf-and-word-text.md) |
| Server hosting on Windows (REQ-018, ADR-0037) | [server-hosting-windows.md](api-notes/server-hosting-windows.md) |
| Server-Sent Events (REQ-030, ADR-0032) | [server-sent-events.md](api-notes/server-sent-events.md) |
| Tauri 2 (desktop app, REQ-017, ADR-0038) | [tauri.md](api-notes/tauri.md) |
| TeamCity — REST API (`/app/rest`, JSON, `TeamCityClient`) | [teamcity.md](api-notes/teamcity.md) |
| YamlDotNet (milestone 3) | [yamldotnet.md](api-notes/yamldotnet.md) |
<!-- END generated: apiNotes -->
