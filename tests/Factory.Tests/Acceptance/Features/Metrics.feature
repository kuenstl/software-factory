@REQ-035
Feature: Metrics
  The factory measures itself like a delivery team: every speed number has a
  quality partner, the numbers are for the team and name no person, and the
  runs suggest what to change in the factory.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned

  Scenario: The metrics of a demo night
    When I start ACME-101 with implement-ticket v1 and v2
    And I start ACME-102 with implement-ticket v2
    And the scheduler ticks
    And the scheduler ticks
    And I open the metrics page
    Then 2 of 3 ended runs finished without help
    And the hidden scenarios passed 3 of 4
    And the gate "Patch guard" passed 2 of 3
    And the tokens per pull request are all tokens divided by 2 pull requests
    And the A/B comparison of ACME-101 names v2 as the better version
    And the A/B comparison of ACME-101 shows 31 changed lines for v1 and 32 for v2

  Scenario: An A/B comparison names the better version only once every run has ended
    When I start ACME-102 with implement-ticket v2
    And I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the A/B comparison of ACME-101 names no better version while it waits for 1 run
    When the scheduler ticks
    Then the A/B comparison of ACME-101 names v2 as the better version

  Scenario: Without ended runs there is nothing to measure
    When I open the metrics page
    Then the metrics page says there is nothing to measure yet
