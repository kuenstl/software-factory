@REQ-032
Feature: Choosing the source control system
  A team says in the orchestrator's settings whether its repository lives on
  Bitbucket Data Center or on GitHub. Only that system is wired; the factory
  pushes, opens pull requests and comments there through the same port.

  Scenario: GitHub is wired when the settings name it
    Given the source control system is configured as GitHub
    When the orchestrator wires the connectors for the configured system
    Then the source control port is the GitHub client
    And the source mirror clones https://github.com/acme/thermostat.git

  Scenario: Bitbucket stays the default
    Given no source control system is configured
    When the orchestrator wires the connectors for the configured system
    Then the source control port is the Bitbucket client

  Scenario: A review finding becomes a GitHub review comment on the head commit
    Given GitHub has pull request 7 with head commit babecafebabecafebabecafebabecafebabecafe
    When the factory comments "Major: night window is not tested at 06:00" on GitHub on line 10 of src/Acme.Thermostat/Thermostat.cs
    Then GitHub receives a review comment on the right side of line 10 at commit babecafebabecafebabecafebabecafebabecafe

  Scenario: Git sends a GitHub token as the password of Basic auth
    Given the source control system is configured as GitHub
    When git authorises a push with the token ghp_example
    Then the header is Basic auth for x-access-token with that token
