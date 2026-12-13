# Local TeamCity sandbox

A TeamCity server and one build agent on your machine, to run the TeamCity connector against a real
server (REQ-015, ADR-92wy). Not part of the product: the scripts are in `tools/teamcity-sandbox/`.
For setting up the factory's real AI run build configuration, see [teamcity.md](teamcity.md).

Tried on 2026-12-13: TeamCity 2026.2.3 from the Docker image, on OpenJDK 17, with its agent and
`record.mjs`; the TeamCity test responses come from that run. The server and agent were started by
hand as the script does, not by `start-teamcity.sh` end to end.

## Licence

TeamCity Professional needs no licence key: up to 100 build configurations and 3 agents. On the
first start TeamCity shows its licence agreement in the browser. Whoever runs the sandbox reads and
accepts it; the scripts do not.

## Steps

The scripts look commands up only in the system directories (`/usr/local/sbin`, `/usr/local/bin`, `/usr/sbin`, `/usr/bin`, `/sbin`, `/bin`), never in one the user can write, and take Java from `JAVA_HOME`: install the tools there (apt packages are).

1. Install JDK 17 or 21, git, curl, unzip and python3, and [Caddy](https://caddyserver.com/docs/install)
   for the HTTPS the factory requires (QUAL-010).
2. `tools/teamcity-sandbox/start-teamcity.sh` downloads TeamCity once into
   `tools/teamcity-sandbox/work/TeamCity-<version>` (`TEAMCITY_VERSION`, default 2026.2.3), starts it
   on `http://localhost:8111`, and Caddy on `https://localhost:8112`. Where download.jetbrains.com is
   not reachable it takes the same files from the official Docker image `jetbrains/teamcity-server`
   through Docker Hub's registry API (no Docker needed), checking the layer's sha256. Data, the
   internal database and logs are in `work/data` and `work/server.log`; delete `work/` to start over.
3. Open `http://localhost:8111` and go through the first start: confirm the data directory, keep the
   internal database (HSQLDB), accept the licence agreement, and create the administrator
   `admin`/`admin` (or set `TEAMCITY_USER` and `TEAMCITY_PASSWORD` for the scripts). The only
   checkbox on the licence page is the opt-in to send anonymous usage statistics, ticked by
   default; untick it if you do not want that. **Accept** accepts the agreement.
4. The script then downloads the agent from the server (`/update/buildAgent.zip`), sets its server
   URL and name (`sandbox-agent`) and starts it. `record.mjs` authorizes it.
5. Trust Caddy's local CA as for the [Jira sandbox](jira-sandbox.md) before pointing the factory at
   `https://localhost:8112`.

## Recording the test responses

`node tools/teamcity-sandbox/record.mjs` (TeamCity running, agent connected) creates project
`SoftwareFactory` with build configuration `SoftwareFactory_AiRun` ("AI run") over a local git
repository made from `samples/demo-repo` with branches `main` and `factory/ACME-101-1`, and the user
`svc-software-factory` (a new random password each run) with an access token, which every recorded call uses. A
new TeamCity has per-project permissions off, so every user may queue, cancel and read builds and
TeamCity refuses the project administrator role; where they are on, the script gives that role.
TeamCity refuses `file://` repositories, so the script serves the repository with `git daemon` on
`git://127.0.0.1:9419` while it runs. The build step waits for a file, so a running build can be
recorded, writes `patch.diff` and `reports/run-report.json`, and reports nine passed tests.

It records into `tests/Factory.Tests/Connectors/Recorded/teamcity`: a queued build (agent disabled),
its cancel through the queue, a running and a finished build, the artifacts, and the build
configuration paused and not. It prints what it does not write: the status for an unknown build
configuration (UNVERIFIED in `docs/api-notes/teamcity.md`), whether a password parameter's value
comes back from the queue, and the 404 answers. Build ids are TeamCity's: the tests' build 2001
becomes the recorded ids, which the script prints.
