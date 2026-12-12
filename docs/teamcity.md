# TeamCity executor: setup guide

The BuildAgentExecutor (REQ-014 AC2, ADR-0015) runs an agent run on a TeamCity
build agent instead of the orchestrator VM. The orchestrator queues one build
per run and reads the result from the build's artifacts. The build never pushes;
the orchestrator checks, verifies and pushes the patch as for every executor.

## How a run flows

1. The orchestrator builds the run's context bundle and zips it together with
   the agent script (`agent/factory-ai-run.sh`), the prompt, the Copilot CLI
   arguments, the base commit, the test command and the timeout.
2. It issues a **one-time link** to that zip: 32 random bytes, valid once and for
   30 minutes (`LinkLifetime`, never shorter than `QueueAllowance`, since the
   build downloads it only when an agent starts it). Only the token's SHA-256
   is kept in memory.
3. It queues the build configuration `SoftwareFactory_AiRun` through the REST API
   (audited as `build.trigger`) with
   - `factory.bundleUrl`: the link, `<OrchestratorUrl>/factory/bundles/<token>`
   - `factory.runId`: the run id, for people reading the build
   - `env.COPILOT_GITHUB_TOKEN`: the Copilot token, as a **password parameter**.

   No Jira, Bitbucket or TeamCity token is sent.
4. The build checks out the product repository with TeamCity's own VCS root,
   downloads and unpacks the zip into `.factory/`, and runs `.factory/agent/run.sh`.
   The script resets the checkout to a clean tree at the base commit (no git
   hooks), reads the orchestrator's settings before the agent can touch them,
   runs the Copilot CLI headless, removes the Copilot token from the
   environment, collects the patch, runs the tests with their own time limit
   and publishes `factory-out/` as artifacts.
5. The orchestrator polls the build (`PollInterval`), downloads the artifacts and
   continues as for every run: patch guard, verification, pull request and review.

## Set up TeamCity

1. **Build configuration.** Put `teamcity/.teamcity/settings.kts` into the
   product repository's `.teamcity/` folder, or merge `AiRun` into your
   versioned settings. Keep the id `SoftwareFactory_AiRun`, or set
   `Factory:Executors:BuildAgent:BuildTypeId` to yours. `.teamcity/` is a
   protected path of every run type, so an agent can never change it.
2. **VCS root.** The configuration uses `DslContext.settingsRoot`, the repository
   that holds the settings. TeamCity's credentials for it should be read-only.
3. **Agent pool.** Give the configuration its own pool of agents that run nothing
   else: the agent and the tests run code written by an AI.
4. **Orchestrator access.** Create a TeamCity access token for a service account
   that may queue builds of this configuration and read their artifacts, and
   store it as the orchestrator's `teamcity-token` secret.
5. **Orchestrator settings** (`appsettings.json`):

   ```json
   "Factory": {
     "Executors": {
       "TeamCity": {
         "Enabled": true,
         "OrchestratorUrl": "https://factory.example.local",
         "BuildTypeId": "SoftwareFactory_AiRun"
       }
     }
   }
   ```

   `OrchestratorUrl` must be `https://` (startup fails otherwise, except for
   `localhost`), because the link is a bearer credential for the bundle. The
   Copilot token is the `copilot-token` secret (`CopilotTokenSecret`).

## What must be checked on the customer's agents

Check these on one agent before the first night. Items marked **(unverified)**
could not be checked when the framework was written.

- [ ] **Linux agent.** `teamcity.agent.jvm.os.name` starts with `Linux` (the
      configuration requires it). The script needs `bash`, `git`, `curl`,
      `unzip` and coreutils `timeout`.
- [ ] **Copilot CLI** installed as `copilot` on the PATH, version **1.0.125** or
      later (`copilot --version`). The flags were checked against 1.0.112 (re-check on 1.0.125).
      Turn off its self-update on agents (`--no-auto-update` is passed).
- [ ] **Copilot token.** A token whose account has a Copilot licence. The CLI reads
      `COPILOT_GITHUB_TOKEN` first. `--secret-env-vars` removes it from the
      environment of the agent's shell commands.
- [ ] **Network from the agent:** the orchestrator (`OrchestratorUrl`, HTTPS, its
      certificate trusted by `curl`), GitHub Copilot's endpoints, and the package
      sources the test command needs (e.g. NuGet). Nothing else is needed; the
      agent gets no MCP servers and URL tools are denied by the run types.
- [ ] **Test tools** of the run types, e.g. the .NET SDK for `dotnet test`.
- [ ] **Password parameter (unverified):** a value sent with the queued build for
      a password parameter defined with an empty default is used by the build and
      hidden in the build log. Run one build and search its log for the token.
- [ ] **DSL details (unverified):** `vcs { root(DslContext.settingsRoot) }`,
      `artifactRules = "factory-out => factory-out"` and
      `failureConditions { executionTimeoutMin = 60 }` load without errors on your
      TeamCity version (TeamCity shows DSL errors on the project's Versioned
      Settings page).
- [ ] **Artifacts:** after a build, `factory-out/` holds `agent-exit-code`,
      `patch.diff`, `run-report.md`, `trajectory.jsonl`, `usage.json` and, when the
      agent finished, `test-output.txt` and `test-exit-code`.
- [ ] **Usage file (unverified):** the orchestrator adds every number whose name
      ends in `tokens` in `usage.json` (`--usage-output-file`). Check that the
      file's token counts are named like that, or the token budget is not
      checked for TeamCity runs.
- [ ] **Execution timeout:** `executionTimeoutMin` (90) is at least the longest
      `timeoutMinutes` of the run types plus `TestTimeout` (15) and the checkout.
- [ ] **Clean workspace:** the configuration asks for a clean checkout
      (`cleanCheckout = true`), and the script rebuilds `.git/config`, removes
      `.git/info` and the git hooks, and ignores the build user's git
      configuration before the agent starts (ADR-0018). Agents of the pool should
      still run nothing but this configuration, and agents that are wiped after
      every build are better still (RISK-006).
- [ ] **git 2.32 or later** on the agent: the script relies on
      `GIT_CONFIG_GLOBAL` and `GIT_CONFIG_NOSYSTEM` (RISK-009).
- [ ] **Network during the tests:** the agent's own network access is denied by
      CLI rules, but the tests (code the agent wrote) run with the agent
      machine's network, without the Copilot token. If that is too much, block
      outbound traffic of the test step on the agents, except the package sources.
- [ ] **Process list:** the prompt is a command-line argument (`copilot -p`), so
      other users on the agent can read it with `ps`. It holds the ticket and the
      spec, never a secret; prompts over 100 KiB are refused.

## Limits

- The token budget is checked after the run: the CLI can be capped by AI credits
  (`--max-ai-credits`) but not by tokens. A run over budget ends `BudgetExceeded`
  with its patch.
- When the orchestrator stops waiting (run timeout plus `QueueAllowance`, 30
  minutes by default), or stops the run, it cancels the build and revokes its
  bundle link (ADR-0018). If the cancel fails, TeamCity's execution timeout ends
  the build. The token used by the orchestrator needs the permission to stop
  builds of the AI configuration.
- A link is in memory: when the orchestrator restarts while a build is queued,
  the build cannot download its bundle and the run ends `Failed`.
- Demo mode runs the same executor against the fake TeamCity, whose simulated
  agent (`DemoTeamCityAgent`) redeems the link in process and returns the canned
  patch instead of running the CLI.
