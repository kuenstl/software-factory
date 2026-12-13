Feature: Runs that change the same files wait for each other
  With night.waitForSharedFiles on, a run waits while another ticket's run
  whose approved plan names the same files runs, has an open pull request,
  or was planned before it and waits itself (REQ-bzw6, ADR-c4wf).

  @REQ-bzw6
  Scenario: A run waits for the other ticket's run and its pull request
    Given the factory runs in demo mode where runs that share files wait
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1
    And I start ACME-102 with implement-ticket v1
    And the scheduler ticks
    Then the ACME-102 run waits for the ACME-101 run while it runs, because both plans change src/Acme.Thermostat/Thermostat.cs
    When the scheduler ticks
    Then the ACME-102 run waits for the pull request of the ACME-101 run, because both plans change src/Acme.Thermostat/Thermostat.cs
    And GET /api/runs for the ACME-102 run says why it waits
    When the pull request of the ACME-101 run is merged
    And the scheduler ticks
    Then the ACME-102 run has ended

  @REQ-bzw6
  Scenario: A run waits behind an earlier run that waits
    Given the factory runs in demo mode where runs that share files wait
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1
    And I start ACME-102 with implement-ticket v1
    And I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And the scheduler ticks
    Then the ACME-101 v2 run waits for the ACME-102 run, planned before it, because both plans change src/Acme.Thermostat/Thermostat.cs

  @REQ-bzw6
  Scenario: Runs that share no file do not wait
    Given the factory runs in demo mode where runs that share files wait
    And ACME-101 and ACME-102 are refined and planned
    And the approved plan of ACME-102 lists only src/Acme.Thermostat/UsageStatistics.cs
    When I start ACME-101 with implement-ticket v1
    And I start ACME-102 with implement-ticket v1
    And the scheduler ticks
    Then the ACME-102 run has ended

  @REQ-bzw6
  Scenario: Runs of one ticket never wait for each other
    Given the factory runs in demo mode where runs that share files wait
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the ACME-101 v1 run has ended
    And the ACME-101 v2 run has ended

  @REQ-bzw6
  Scenario: Without the switch runs that share files start side by side
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1
    And I start ACME-102 with implement-ticket v1
    And the scheduler ticks
    Then the ACME-102 run has ended
