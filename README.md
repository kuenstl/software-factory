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

## Status

| Milestone | State |
| --- | --- |
| 1. Skeleton and demo mode | Done |
| 2. Connectors | Done |
| 3. Factory configuration and context bundle | Done |
| UI refresh (Künstl brand, "Needs you" overview) | Done |
| 4. Copilot SDK executor | Done; live run with a Copilot login is the manual check in `docs/copilot-executor.md` |
| 5. Refinement chat | Done |
| 6. Planner, scheduler, patch guard, verification, results, morning report | Done |
| 7. Risk-based review | Done (demo reviewer; the Copilot reviewer is checked by hand like the executor) |
| 8. TeamCity executor | Done against the fake TeamCity; the first run on a real agent follows the checklist in `docs/teamcity.md` |
| 9. Hardening | Real mode on the desktop backend done (REQ-031); connectivity checks and token expiry (REQ-008) not started |
| 10. Desktop app and server hosting | JSON API done; Svelte UI, Tauri app, installer and Windows Server hosting planned in [docs/desktop-and-server.md](docs/desktop-and-server.md) |

The plan is in [docs/IMPLEMENTATION.md](docs/IMPLEMENTATION.md); rules for
contributors and agents in [AGENTS.md](AGENTS.md).

## License

MIT, see [LICENSE](LICENSE). Bundled fonts and icons keep their own licenses
(SIL OFL 1.1 and ISC); they and the build dependencies are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Contributions: see
[CONTRIBUTING.md](CONTRIBUTING.md); security reports: see [SECURITY.md](SECURITY.md).
