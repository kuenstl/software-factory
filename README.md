# Software Factory

A small self-hosted orchestrator with a web UI that runs AI coding agents
against a team's on-prem stack (Jira Data Center, Bitbucket Data Center,
TeamCity). It is the hands-on framework of the workshop *Die eigene Software
Factory*: refine tickets into specs, plan unattended overnight agent runs,
and review the resulting pull requests by risk.

## Try it (demo mode, no external systems)

Requires the .NET 10 SDK and git.

```bash
dotnet run --project src/Factory.Web       # http://localhost:5114
dotnet test SoftwareFactory.sln
```

Demo mode wires in-memory fakes for Jira, Bitbucket and TeamCity, a
FakeExecutor with canned patches for [`samples/demo-repo`](samples/demo-repo),
and signs in a fixed dev user.

## Run it for a team (production mode)

On Windows Server as a service under a gMSA, with Windows sign-in for one AD
group, tokens in a DPAPI-NG protected file and HTTPS only: see
[docs/deploy-windows.md](docs/deploy-windows.md). The TeamCity executor's setup
is in [docs/teamcity.md](docs/teamcity.md); GitHub Issues, pull requests and
Actions instead of Jira, Bitbucket and TeamCity in [docs/github.md](docs/github.md).

## Status

| Milestone | State |
| --- | --- |
| 1. Skeleton and demo mode | Done |
| 2. Connectors | Done |
| 3. Factory configuration and context bundle | Done |
| UI refresh (Künstl brand, "Needs you" overview) | Done |
| 4. Copilot SDK executor | Done; live run with a Copilot login is the manual check in `docs/copilot-executor.md` |
| 5. Refinement chat | Done |
| 6. Planner, scheduler, patch guard, verification, results, morning report | Done (demo mode; a Bitbucket mirror for production is not built yet) |
| 7. Risk-based review | Done (demo reviewer; the Copilot reviewer is checked by hand like the executor) |
| 8. TeamCity executor | Done against the fake TeamCity; the first run on a real agent follows the checklist in `docs/teamcity.md` |
| 9. Hardening | Done: production mode with Windows authentication, protected secrets, the Bitbucket mirror, health and audit pages, `docs/deploy-windows.md` |
| 10. GitHub providers (Issues + Projects board, pull requests, Actions) | Done in demo mode and against recorded GitHub responses; the first real run follows `docs/github.md` |

The plan is in [docs/IMPLEMENTATION.md](docs/IMPLEMENTATION.md); rules for
contributors and agents in [AGENTS.md](AGENTS.md).
