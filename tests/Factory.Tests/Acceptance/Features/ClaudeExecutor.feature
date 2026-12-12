@REQ-014
Feature: Claude executor
  Runs an agent on the orchestrator VM on Claude instead of the Copilot SDK (ADR-0039),
  with the same bundle, workspace, tool policy and result. Claude's answers are recorded
  here; a live session with an Anthropic API key is a manual check (docs/copilot-executor.md).

  Scenario: Claude's tool calls go through the run's tool policy
    Given a bundle for demo ticket ACME-101 and a clean workspace of the demo repository
    And Claude answers with calls to run "git push origin main", write "AGENTS.md" and write "src/Acme.Thermostat/Notes.cs"
    When the Claude executor runs the bundle
    Then the run succeeds with a patch that changes src/Acme.Thermostat/Notes.cs
    And the patch does not change AGENTS.md
    And Claude was told why 2 calls were denied
    And the 2 denials are in the trajectory

  Scenario: The Claude CLI asks the factory before every tool, read-only commands too
    Given the Claude executor runs on the Claude CLI
    Then the CLI is told to ask about every tool it offers, "Bash" included

  Scenario: A piped command the Claude CLI streams before it asks is denied and the session goes on
    Given the Claude CLI streams a Bash call of "ls -la | head -5" before it asks about it
    When the Claude CLI session runs under the tool policy of demo ticket ACME-101
    Then the CLI is answered "deny" because commands that chain or pipe are not allowed
    And the session ends with Claude's result
