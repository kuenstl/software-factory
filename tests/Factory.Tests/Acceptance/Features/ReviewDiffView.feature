@REQ-021
Feature: Diff review view
  The review board draws each hunk as a diff with line numbers and shows each kept
  finding below its line. The API gives what it needs: the hunk with its line
  numbers and findings that name a line inside their hunk.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved
    When I plan ACME-101 with implement-ticket v1 and v2 to start now
    And the scheduler ticks

  Scenario: Every hunk comes with its line numbers
    When the client reads /api/review
    Then every hunk in the response starts with its old and new line numbers

  Scenario: Every kept finding names a line of its hunk
    When the client reads /api/review
    Then the response has kept findings
    And every kept finding in the response names a new line of its hunk
