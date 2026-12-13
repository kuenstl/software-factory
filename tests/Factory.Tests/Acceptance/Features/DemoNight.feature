Feature: A night of the factory
  Start runs for approved plans, let the scheduler run them, guard and verify
  the patches, open pull requests, and read the runs on the Implementation page.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned

  @REQ-003
  Scenario: Two prompt versions of one ticket become an A/B pair
    When I start ACME-101 with implement-ticket v1 and v2
    Then 2 runs are planned in one experiment group
    And each run records the commit of factory/

  @REQ-003
  Scenario: A Prompt lab run that names no executor runs on the first configured one
    When I start ACME-101 with implement-ticket v1 and v2 without naming an executor
    Then 2 runs are planned on the fake executor

  @REQ-003
  Scenario: A ticket without an approved plan cannot be started
    When I try to start ACME-103 with implement-ticket v2
    Then starting is refused because "ACME-103 has no approved plan"

  @REQ-003 @REQ-034
  Scenario: An approved spec without an approved plan cannot be started
    Given ACME-104 is refined and approved
    When I try to start ACME-104 with implement-ticket v2
    Then starting is refused because "ACME-104 has no approved plan"

  @REQ-003
  Scenario: The page shows the night against its limit
    When I start ACME-101 with implement-ticket v1 and v2
    Then the budget for tonight shows 2 of 12 runs and 800000 tokens

  @REQ-004
  Scenario: A run starts outside the night window
    Given the time is 15:00
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run has finished

  @REQ-004
  Scenario: The scheduler runs at most the parallel limit per tick
    When I start ACME-101 with implement-ticket v1 and v2
    And I start ACME-102 with implement-ticket v1
    And the scheduler ticks
    Then 2 runs have finished and 1 is still planned

  @REQ-005 @REQ-013
  Scenario: A good run becomes a pull request, linked in Jira, with its scenario score
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And the hidden scenarios ran through the Reqnroll step definitions in tests/Acme.Thermostat.Tests/Steps
    And Bitbucket has a pull request "ACME-101: Night mode lowers the target temperature (run 1)" from factory/ACME-101-1
    And the pull request description holds the run report
    And Jira has a comment on ACME-101 linking the pull request
    And the audit log records the push, the pull request and the Jira comment by "factory"

  @REQ-006
  Scenario: A patch that changes a file the plan does not list names it
    Given the approved plan of ACME-101 lists only src/Acme.Thermostat/Thermostat.cs
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the Implementation page shows 1 file outside the plan for the run: tests/Acme.Thermostat.Tests/ThermostatTests.cs
    And the pull request description names tests/Acme.Thermostat.Tests/ThermostatTests.cs as outside the plan

  @REQ-006
  Scenario: A patch that stays inside its plan names no other file
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the Implementation page shows no file outside the plan for the run

  @REQ-012
  Scenario: A patch that skips a test is rejected and nothing is pushed
    When I start ACME-102 with implement-ticket v2
    And the scheduler ticks
    Then the run is rejected because it "adds a skip or ignore"
    And Bitbucket has no pull request

  @REQ-006 @REQ-012 @REQ-013
  Scenario: The Implementation page after a demo night
    When I start ACME-101 with implement-ticket v1 and v2
    And I start ACME-102 with implement-ticket v2
    And the scheduler ticks
    And the scheduler ticks
    Then the Implementation page lists 3 runs, newest first
    And it shows the rejected patch of ACME-102 with its reason
    And it shows the scenario scores 1 of 2 for v1 and 2 of 2 for v2
    And the v1 run is categorised "missing tests"
    And every finished run of ACME-101 shows it finished, its steps, its duration and its tokens out of 400000
    And the rejected run of ACME-102 shows it was rejected by the patch guard

  @REQ-006
  Scenario: Older runs load below the latest 50
    Given 60 runs have finished
    Then the Implementation page lists 50 runs, newest first, and offers older runs
    When I load older runs
    Then the Implementation page lists 60 runs, newest first, and offers no older runs

  @REQ-006
  Scenario: A run's own page shows what the run did and why it stopped
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run's page shows its summary, its steps, its test output, its patch and its trajectory

  @REQ-006
  Scenario: A running run's page shows what it is doing
    When I start ACME-101 with implement-ticket v2
    And the run is running with the agent working, 2 trajectory lines and 1500 tokens so far
    Then the run's page shows it has not ended, "agent working", 2 trajectory lines and 1500 tokens

  @REQ-006
  Scenario: A blocked run's page shows its open question
    When I start ACME-101 with triage v1
    And the scheduler ticks
    Then the run's page shows it was "blocked with open questions" with 1 open question
