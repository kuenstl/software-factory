@REQ-016
Feature: "Needs you" overview
  The overview lists what waits for a person, grouped by the four stages of
  the factory, each with the action that clears it.

  Scenario: Fresh demo tickets wait for refinement as one item
    Given the factory runs in demo mode
    When I open the overview page
    Then "Choose one" is listed for 8 tickets in stage I
    And its detail is "Not refined yet: ACME-101, ACME-102, ACME-103 and 5 more"
    And the navigation shows 1 item for I Refine

  Scenario: A broken configuration comes first
    Given the factory runs in demo mode with a broken factory configuration
    When I open the overview page
    Then the first item is "Fix factory/" with 1 problem

  Scenario: Every ticket stays listed
    Given the factory runs in demo mode
    When I open the overview page
    Then the ticket list shows ACME-101 "Night mode lowers the target temperature" as not refined

  Scenario: A run's report waits until someone reads it
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with triage v1
    And the scheduler ticks
    And I open the overview page
    Then "Read the report" is listed for ACME-101 in stage III
    When I mark the report of the latest run as read
    And I open the overview page
    Then nothing is listed in stage III
    And the audit log records "run.read" for the latest run

  Scenario: A later run of the same ticket replaces the earlier report
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with triage v1
    And the scheduler ticks
    And I start ACME-101 with triage v1
    And I open the overview page
    Then nothing is listed in stage III

  Scenario: A run type that keeps running out of budget is listed
    Given the factory runs in demo mode
    And 3 runs of implement-ticket ended over budget today
    When I open the overview page
    Then "Check the budget" is listed for implement-ticket under Factory
    And its detail is "3 of 3 runs in the last 7 days ended over budget or timed out"

  Scenario: Two runs over budget are not a pattern yet
    Given the factory runs in demo mode
    And 2 runs of implement-ticket ended over budget today
    When I open the overview page
    Then no budget warning is listed
