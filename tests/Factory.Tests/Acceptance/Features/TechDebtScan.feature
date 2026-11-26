@REQ-021
Feature: Tech-debt scan
  A report-level run reads the code and reports tech debt. It changes
  nothing and writes nothing outside the factory; the morning report lists
  its findings as candidates for new tickets.

  Scenario: A night's scan lists its findings in the morning report
    Given the factory runs in demo mode
    When I plan ACME-106 with tech-debt-scan v1 to start now
    And the scheduler ticks
    Then the run succeeded without verification or anything written outside the factory
    And the morning report lists 5 findings of ACME-106
    And the morning report suggests no improvements
