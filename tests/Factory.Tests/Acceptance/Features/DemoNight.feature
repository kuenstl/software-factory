Feature: A night of the factory
  Plan runs for approved specs, let the scheduler run them, guard and verify
  the patches, open pull requests, and read the morning report.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved

  @REQ-003
  Scenario: Two prompt versions of one ticket become an A/B pair
    When I plan ACME-101 with implement-ticket v1 and v2 to start now
    Then 2 runs are planned in one experiment group
    And each run records the commit of factory/

  @REQ-003
  Scenario: A ticket without an approved spec cannot be planned
    When I try to plan ACME-103 with implement-ticket v2 to start now
    Then planning is refused because "ACME-103 has no approved refinement"

  @REQ-003
  Scenario: The planner shows the night against its limit
    When I plan ACME-101 with implement-ticket v1 and v2 to start now
    Then the budget for tonight shows 2 of 12 runs and 800000 tokens

  @REQ-004
  Scenario: Runs for tonight wait for the night window
    Given the time is 15:00
    When I plan ACME-101 with implement-ticket v2 for tonight
    And the scheduler ticks
    Then the run is still planned
    When the time is 22:05
    And the scheduler ticks
    Then the run has finished

  @REQ-004
  Scenario: The scheduler runs at most the parallel limit per tick
    When I plan ACME-101 with implement-ticket v1 and v2 to start now
    And I plan ACME-102 with implement-ticket v1 to start now
    And the scheduler ticks
    Then 2 runs have finished and 1 is still planned

  @REQ-005 @REQ-013
  Scenario: A good run becomes a pull request, linked in Jira, with its scenario score
    When I plan ACME-101 with implement-ticket v2 to start now
    And the scheduler ticks
    Then the run succeeded with 3 of 3 hidden scenarios passed
    And Bitbucket has a pull request "ACME-101: Night mode lowers the target temperature (run 1)" from factory/ACME-101-1
    And the pull request description holds the run report
    And Jira has a comment on ACME-101 linking the pull request
    And the audit log records the push, the pull request and the Jira comment by "factory"

  @REQ-012
  Scenario: A patch that skips a test is rejected and nothing is pushed
    When I plan ACME-102 with implement-ticket v2 to start now
    And the scheduler ticks
    Then the run is rejected because it "adds a skip or ignore"
    And Bitbucket has no pull request

  @REQ-006 @REQ-012 @REQ-013
  Scenario: The morning report of a demo night
    When I plan ACME-101 with implement-ticket v1 and v2 to start now
    And I plan ACME-102 with implement-ticket v2 to start now
    And the scheduler ticks
    And the scheduler ticks
    Then the morning report lists 3 runs
    And it shows the rejected patch of ACME-102 with its reason
    And it shows the scenario scores 2 of 3 for v1 and 3 of 3 for v2
    And the A/B comparison of ACME-101 names v2 as the better version
    And the v1 run is categorised "missing tests"
    And every finished run of ACME-101 shows it finished, its steps, its duration and its tokens out of 400000
    And the rejected run of ACME-102 shows it was rejected by the patch guard
