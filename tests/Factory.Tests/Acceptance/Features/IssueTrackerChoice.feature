@REQ-039
Feature: Choosing the issue tracker
  A team says in the orchestrator's settings whether its tickets live in Jira
  Data Center or in GitHub Issues. Only that system is wired; the factory reads
  tickets, comments and creates sub-tasks there through the same port.

  Scenario: GitHub Issues is wired when the settings name it
    Given the issue tracker is configured as GitHub Issues of acme/webshop
    When the orchestrator wires the connectors for the configured tracker
    Then the issue tracker port is the GitHub Issues client for acme/webshop

  Scenario: Jira stays the default
    Given no issue tracker is configured
    When the orchestrator wires the connectors for the configured tracker
    Then the issue tracker port is the Jira client

  Scenario: Issues become tickets, pull requests and sub-issues do not
    Given GitHub has issues 1 and 2, pull request 3 and issue 4 as a sub-issue of issue 1 in acme/webshop
    When the factory syncs the tickets from GitHub Issues
    Then the tickets are WEBSHOP-1 and WEBSHOP-2
    And the audit log says "2 tickets synced from GitHub Issues"

  Scenario: The first-run check asks for the GitHub token, not the Jira token
    Given this machine's settings choose GitHub Issues, GitHub and GitHub Actions for acme/webshop
    When the first-run check runs
    Then the tokens it asks for are github-token and copilot-token
