@REQ-016
Feature: "Needs you" overview
  The overview lists what waits for a person, grouped by the four stages of
  the factory, each with the action that clears it.

  Scenario: Fresh demo tickets wait for refinement
    Given the factory runs in demo mode
    When I open the overview page
    Then "Refine" is listed for ACME-101, ACME-102, ACME-103, ACME-104, ACME-105 and ACME-106 in stage I
    And the navigation shows 6 items for I Refine

  Scenario: A broken configuration comes first
    Given the factory runs in demo mode with a broken factory configuration
    When I open the overview page
    Then the first item is "Fix factory/" with 1 problem

  Scenario: Every ticket stays listed
    Given the factory runs in demo mode
    When I open the overview page
    Then the ticket list shows ACME-101 "Night mode lowers the target temperature" as "Not refined"
