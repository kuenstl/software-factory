@REQ-025
Feature: Tech-debt scan
  A report-level run reads the code and reports tech debt. It changes
  nothing and writes nothing outside the factory; the metrics page lists
  its findings as candidates for new tickets.

  Scenario: A scan lists its findings on the metrics page
    Given the factory runs in demo mode
    When I start ACME-106 with tech-debt-scan v1
    And the scheduler ticks
    Then the run succeeded without verification or anything written outside the factory
    And the metrics page lists 5 findings of ACME-106
    And the metrics page suggests no improvements
