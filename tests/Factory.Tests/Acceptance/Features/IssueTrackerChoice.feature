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

  @REQ-002
  Scenario: A Jira ticket links to its page in Jira
    Given no issue tracker is configured
    When the orchestrator wires the connectors for the configured tracker
    Then the page of issue ACME-16 is https://jira.example.test/browse/ACME-16

  @REQ-002
  Scenario: A GitHub ticket links to its issue on GitHub
    Given the issue tracker is configured as GitHub Issues of acme/webshop
    When the orchestrator wires the connectors for the configured tracker
    Then the page of issue WEBSHOP-16 is https://github.com/acme/webshop/issues/16

  Scenario: Issues become tickets, pull requests and sub-issues do not
    Given GitHub has issues 1 and 2, pull request 3 and issue 4 as a sub-issue of issue 1 in acme/webshop
    When the factory syncs the tickets from GitHub Issues
    Then the tickets are WEBSHOP-1 and WEBSHOP-2
    And the audit log says "2 tickets synced from GitHub Issues"

  Scenario: A ticket the tracker does not list leaves the list
    Given the factory database still holds the demo ticket ACME-101
    And GitHub has issues 1 and 2, pull request 3 and issue 4 as a sub-issue of issue 1 in acme/webshop
    When the factory syncs the tickets from GitHub Issues
    Then the tickets are WEBSHOP-1 and WEBSHOP-2

  Scenario: The first-run check asks for the GitHub token, not the Jira token
    Given this machine's settings choose GitHub Issues, GitHub and GitHub Actions for acme/webshop
    And the GitHub token source is "Store"
    When the first-run check runs
    Then the tokens it asks for are github-token and copilot-token

  Scenario: The first-run check takes the GitHub CLI's sign-in in place of a stored GitHub token
    Given this machine's settings choose GitHub Issues, GitHub and GitHub Actions for acme/webshop
    When the first-run check runs
    Then the GitHub token is optional and no token is missing

  Scenario: The GitHub token comes from the GitHub CLI's sign-in by default
    Given the issue tracker is configured as GitHub Issues of acme/webshop
    When the orchestrator wires the connectors for the configured tracker
    Then the GitHub token is asked from the GitHub CLI first

  Scenario: A stored GitHub token can be required instead
    Given the issue tracker is configured as GitHub Issues of acme/webshop
    And the GitHub token source is "Store"
    When the orchestrator wires the connectors for the configured tracker
    Then the GitHub token is read from the secret store only

  Scenario: An issue's acceptance criteria are the list under its heading
    Given GitHub issue 5 of acme/webshop lists three items under "## Acceptance criteria"
    When the factory reads the ticket WEBSHOP-5
    Then its acceptance criteria are those three items
