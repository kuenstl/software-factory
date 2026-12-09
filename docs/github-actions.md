# Running the agent on GitHub Actions

The build-agent executor (REQ-014 AC2, REQ-032, ADR-0034) can run its AI builds on GitHub Actions
instead of TeamCity (docs/teamcity.md). It runs the same agent script, `agent/factory-ai-run.sh`, and
reads the same result files.

## How a run goes

1. The orchestrator builds the run's bundle zip and puts a one-time link to it at
   `<OrchestratorUrl>/factory/bundles/<token>`.
2. It dispatches the workflow `factory-ai-run.yml` on the base branch with the inputs
   `factory_bundleUrl` and `factory_runId`, audited as `build.trigger`. GitHub answers with the run id.
3. The runner checks out the product repository, downloads and unpacks the bundle and runs the
   agent script. The agent step alone gets `COPILOT_GITHUB_TOKEN` from a repository secret.
4. The workflow uploads `factory-out/` as the artifact `factory-out`. The orchestrator polls the run,
   reads `factory-out/patch.diff` and the other files from the artifact, verifies the patch and pushes.

The runner gets no issue tracker, source control or build server token: the job token can only
read the repository and the checkout does not keep it. Dispatch inputs are shown with the run, so the
bundle link works once and only for `LinkLifetime`.

## Setup

1. **Workflow.** Copy `github-actions/factory-ai-run.yml` to `.github/workflows/factory-ai-run.yml`
   of the product repository, on its base branch. Another file name goes into
   `Factory:Executors:BuildAgent:BuildTypeId`.
2. **Runner.** Register a self-hosted Linux runner with the labels `self-hosted, linux, software-factory`
   that reaches the orchestrator's `OrchestratorUrl` over HTTPS and has bash, git, curl, unzip,
   coreutils `timeout`, the Copilot CLI as `copilot` and the run type's test tools (e.g. dotnet).
3. **Copilot token.** Store it as the repository (or environment) secret `COPILOT_GITHUB_TOKEN`.
4. **Orchestrator token.** Store a GitHub token that may dispatch workflows and read runs and their
   artifacts as `github-token` (`dotnet run --project src/Factory.Web -- secrets set github-token`).
   When the repository is on GitHub too (REQ-031), the same token also pushes and opens pull requests.
5. **Settings.**

   ```json
   "Factory": {
     "Mode": "Production",
     "BuildServer": "GitHubActions",
     "Repository": { "Owner": "acme", "Name": "thermostat" },
     "GitHub": { "BaseUrl": "https://api.github.com" },
     "Executors": { "BuildAgent": { "Enabled": true, "OrchestratorUrl": "https://factory.example.com" } }
   }
   ```

   For GitHub Enterprise Server set `Factory:GitHub:BaseUrl` to `https://HOSTNAME/api/v3`; if it does
   not know API version `2026-03-10`, set `Factory:GitHub:ApiVersion`, and check that a dispatch still
   answers with the run id (the orchestrator says so if it does not).

## Checking it

Plan one run on `build-agent`, start it and watch the workflow run named "Software Factory run <id>".
The audit page shows `build.trigger`, and `build.cancel` when the factory stopped the run.
