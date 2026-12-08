@REQ-028
Feature: Triage runs
  A report-level run reads a new ticket and the code it is about before
  anyone refines it: what kind of work it is, what is missing and which run
  type fits. It changes nothing and writes nothing outside the factory.

  Scenario: A triage lists the kind, the run type and the questions for the reporter
    Given the factory runs in demo mode
    When I plan ACME-103 with triage v1 to start now
    And the scheduler ticks
    Then the run succeeded without verification or anything written outside the factory
    And the morning report lists 6 findings of ACME-103
    And the findings of ACME-103 name the kind "feature" and the run type "implement-ticket"
