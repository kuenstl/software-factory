@REQ-033
Feature: Choosing the build server
  A team says in the orchestrator's settings whether the build-agent executor
  runs its AI builds on TeamCity or on GitHub Actions. Only that system is
  wired. GitHub Actions gets the one-time bundle link as a workflow input and
  never a token: the Copilot token is a repository secret there.

  Scenario: GitHub Actions is wired when the settings name it
    Given the build server is configured as GitHubActions
    When the orchestrator wires the connectors for the configured build server
    Then the build server port is the GitHub Actions client
    And the build-agent executor dispatches factory-ai-run.yml without the Copilot token

  Scenario: TeamCity stays the default
    Given no build server is configured
    When the orchestrator wires the connectors for the configured build server
    Then the build server port is the TeamCity client

  Scenario: A run's bundle link becomes a workflow input
    Given GitHub Actions accepts a dispatch of factory-ai-run.yml
    When the factory dispatches factory-ai-run.yml on main with the bundle link of run 17
    Then GitHub receives the inputs factory_bundleUrl and factory_runId on main

  Scenario: The run's result is read from the factory-out artifact
    Given workflow run 9001 published the artifact factory-out with patch.diff
    When the factory lists the artifacts of workflow run 9001
    Then it gets factory-out/patch.diff
