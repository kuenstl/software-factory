@REQ-026
Feature: Diff review view
  The review board draws each hunk as a diff with line numbers and shows each kept
  finding below its line. The API gives what it needs: the hunk with its line
  numbers and findings that name a line inside their hunk.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks

  Scenario: Every hunk comes with its line numbers
    When the client reads /api/review
    Then every hunk in the response starts with its old and new line numbers

  Scenario: Every kept finding names a line of its hunk
    When the client reads /api/review
    Then the response has kept findings
    And every kept finding in the response names a new line of its hunk

  Scenario: Every pull request names the ticket and prompt version of its run
    When the client reads /api/review
    Then every pull request in the response names ACME-101 and the prompt version and night of its run
    And the response has a pull request for implement-ticket v1 and one for v2

  Scenario: The review list and each pull request's review are separate pages
    Then ui/src/routes has the page review
    And ui/src/routes has the page review/[id]
    And every page under ui/src/routes below a list page shows a breadcrumb to it
