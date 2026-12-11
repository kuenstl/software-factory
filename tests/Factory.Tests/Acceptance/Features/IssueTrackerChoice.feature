@REQ-039
Feature: GitHub Issues as the issue tracker
  A team whose tickets are GitHub issues says so in the orchestrator's settings. The
  repository's issues become the factory's tickets, keyed after a board name or the
  repository's name. Refinement writes sub-issues and the spec comment there, a new
  feature becomes a GitHub issue, and the tickets are planned as Jira tickets are.

  Scenario: GitHub Issues are wired when the settings name them
    Given the issue tracker is configured as GitHub for the repository acme/Flow.App
    When the orchestrator wires the connectors for the configured issue tracker
    Then the issue tracker port is the GitHub issues client
    And GitHub issue 42 is the ticket flow-app-42

  Scenario: A board name keys the tickets
    Given the issue tracker is configured as GitHub for the repository acme/thermostat
    And the board name is "Flow"
    When the orchestrator wires the connectors for the configured issue tracker
    Then GitHub issue 42 is the ticket flow-42

  Scenario: Jira stays the default
    Given no issue tracker is configured
    When the orchestrator wires the connectors for the configured issue tracker
    Then the issue tracker port is the Jira client

  Scenario: The GitHub token comes from the GitHub CLI's sign-in by default
    Given the issue tracker is configured as GitHub for the repository acme/thermostat
    When the orchestrator wires the connectors for the configured issue tracker
    Then the GitHub token is asked from the GitHub CLI first

  Scenario: A stored token can be required instead
    Given the issue tracker is configured as GitHub for the repository acme/thermostat
    And the GitHub token source is "Store"
    When the orchestrator wires the connectors for the configured issue tracker
    Then the GitHub token is read from the secret store only

  Scenario: The repository's issues are the tickets
    Given the demo factory takes its tickets from GitHub issues
    Then the tickets thermostat-101 to thermostat-108 are synced from GitHub
    And the health page names GitHub as the issue tracker

  Scenario: Approving a refinement writes sub-issues and the spec comment to the GitHub issue
    Given the demo factory takes its tickets from GitHub issues
    When I refine and approve the ticket thermostat-102
    Then thermostat-102 has a sub-issue per sub-task and a comment with the spec in Markdown
    And the audit log names the writes issues.subtask and issues.comment

  Scenario: An approved new feature becomes a GitHub issue that can be planned
    Given the demo factory takes its tickets from GitHub issues
    When I refine and approve the new feature "Frost protection"
    Then the GitHub issue thermostat-109 is created and synced as a ticket
    And the plan of thermostat-109 can be written

  Scenario: A planned GitHub issue runs at night like a Jira ticket
    Given the demo factory takes its tickets from GitHub issues
    When I refine and approve the ticket thermostat-101
    And the plan of thermostat-101 is approved
    And the night runner ticks
    Then the run of thermostat-101 pushed a branch factory/thermostat-101-<run> and commented on the GitHub issue

  Scenario: Jira issues cannot be added as context when the tickets are GitHub issues
    Given the demo factory takes its tickets from GitHub issues
    When I start refining the ticket thermostat-101
    Then the Jira issue ACME-102 cannot be added as context because "Jira is not configured"

  Scenario: Only GitHub issues named in the chat join the context when the tickets are GitHub issues
    Given the demo factory takes its tickets from GitHub issues
    When I start refining the ticket thermostat-101
    And I name "Like ACME-102, see acme/thermostat-app#12" in the chat
    Then the refinement's context is only the GitHub issue acme/thermostat-app#12
    And naming only "ACME-104" in the chat is refused because "Name a GitHub issue such as owner/repo#12"
