Feature: Implementation in small tasks with a review per task
  A task loop run plans small tasks, implements each one in a fresh session,
  reviews it in another fresh session and fixes it until the review is clean,
  before the usual guard, verification and pull request (ADR-0017).

  @REQ-017
  Scenario: A task loop run fixes a spec deviation before the pull request
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved
    When I plan ACME-101 with implement-in-tasks v1 to start now
    And the scheduler ticks
    Then the run succeeded with 3 of 3 hidden scenarios passed
    And the run's steps hold, in this order:
      | step                                                                  |
      | Plan: 2 tasks                                                         |
      | Task 1: implemented (round 0)                                         |
      | Task 1: review: not spec compliant, 2 important                       |
      | Task 1: implemented (round 1)                                         |
      | Task 1: fix round 1/2 (2 addressed, 0 open)                           |
      | Task 1: complete (review clean)                                       |
      | Task 2: implemented (round 0)                                         |
      | Task 2: review: spec compliant                                        |
      | Task 2: complete (review clean)                                       |
    And the run's patch is the one-shot patch of ACME-101
    And the run's token usage includes "planner" and "task-review"
    And Bitbucket has a pull request "ACME-101: Night mode lowers the target temperature (run 1)" from factory/ACME-101-1

  @REQ-017
  Scenario: Findings still open at the cap end the run without a pull request
    Given the factory runs in demo mode with implement-in-tasks allowing 0 fix rounds
    And ACME-101 and ACME-102 are refined and approved
    When I plan ACME-101 with implement-in-tasks v1 to start now
    And the scheduler ticks
    Then the run failed with the open question "Task 1 did not pass its review after 0 fix rounds"
    And the run is categorised "prompt"
    And Bitbucket has no pull request

  @REQ-017
  Scenario: The task loop is refused on an executor that cannot run it
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved
    When I try to plan ACME-101 with implement-in-tasks v1 on teamcity to start now
    Then planning is refused because "Run type implement-in-tasks runs as a task loop, which executor teamcity does not support"

  @REQ-017
  Scenario: A run planned before its run type became a task loop fails with the reason
    Given the factory runs in demo mode with a copy of its configuration
    And ACME-101 and ACME-102 are refined and approved
    When I plan ACME-101 with implement-ticket v2 on teamcity to start now
    And implement-ticket becomes a task loop
    And the scheduler ticks
    Then the run failed with the summary "Run type implement-ticket runs as a task loop, which executor teamcity does not support."
