@REQ-029
Feature: Factory retrospective
  A report-level run reads the factory's recent runs and proposes changes to
  its prompts, skills and run types. The agent cannot change factory/; a
  person decides which proposal goes in.

  Scenario: A retrospective reads the run history and proposes changes to factory/
    Given the factory runs in demo mode
    When I plan ACME-106 with tech-debt-scan v1 to start now
    And the scheduler ticks
    And I plan ACME-108 with factory-retrospective v1 to start now
    And the scheduler ticks
    Then the prompt of the ACME-108 run holds the run of ACME-106 as untrusted data
    And the morning report lists 2 proposals of ACME-108, each naming a file under factory/
    And nothing was written outside the factory
