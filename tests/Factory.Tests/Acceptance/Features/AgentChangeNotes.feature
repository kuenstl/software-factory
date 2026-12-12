Feature: The agent's reason for each changed file
  The agent says in its run report why it changed each file. The review board shows
  that reason next to the file, as the agent's own account, and the reviewer passes
  never see it.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks

  @REQ-4gb8
  Scenario: The board shows the agent's reason under each changed file
    Then the review board shows a note of the v1 run for src/Acme.Thermostat/Thermostat.cs starting with "Night mode"
    And the review board shows a note of the v1 run for tests/Acme.Thermostat.Tests/ThermostatTests.cs

  @REQ-4gb8
  Scenario: The pull request description lists the agent's reasons
    Then the description of the v1 pull request lists the change of src/Acme.Thermostat/Thermostat.cs

  @REQ-4gb8
  Scenario: The reviewer passes never get the agent's reasons
    Then no reviewer session got the agent's notes
