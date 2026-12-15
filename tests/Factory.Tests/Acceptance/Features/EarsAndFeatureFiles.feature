@REQ-038
Feature: EARS rules and separate feature files
  Every rule is an EARS sentence; its examples become a visible feature file
  for the agent and, for the examples the team keeps back, a hidden one that
  only the orchestrator sees.

  Scenario: A rule that is not written in EARS is refused
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I accept every proposal until the rules
    And I answer "the thermostat shall reject odd targets"
    Then the agent explains the EARS form
    And the chat stays on the rules

  Scenario: The draft shows the EARS rules and splits the examples into visible and hidden feature files
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    Then rule 1 reads "While it is between 22:00 and 05:59, the thermostat shall use a target 3 °C below the set target" as a "state-driven" rule
    And the visible feature file of rule 1 has the step "When it is 23:00"
    And the hidden feature file of rule 1 has the step "When it is 05:59"
    And the visible feature file of rule 1 does not have the step "When it is 05:59"
    And the spec names the feature files but lists no example

  Scenario: The developer chooses which examples are hidden
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I show example 2 of rule 1
    And I show example 2 of rule 2
    Then there is no hidden feature file
    When I hide example 1 of rule 2
    And I hide example 2 of rule 2
    Then approving is refused because "Every rule keeps a visible example" is missing

  Scenario: The bundle of a run carries the visible feature files and no hidden scenario
    Given the factory runs in demo mode
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v3
    And the scheduler ticks
    Then the run's bundle holds 2 feature files in features/ and no hidden scenario

  # AC10, ADR-xj9m: hidden scenarios are off unless Factory:Scenarios:Hidden=true.
  Scenario: Without the setting, hidden scenarios are off
    Given the factory runs in demo mode without a hidden-scenario setting
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    Then there is no hidden feature file
    And hiding example 1 of rule 1 is refused because "Hidden scenarios are turned off on this factory (Factory:Scenarios:Hidden)."

  # AC10, ADR-xj9m: Factory:Scenarios:Hidden=false, for a workshop that wants no hidden scenarios and no generated step code.
  Scenario: With hidden scenarios turned off, every example is visible
    Given the factory runs in demo mode with hidden scenarios turned off
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    Then there is no hidden feature file
    And the visible feature file of rule 1 has the step "When it is 05:59"
    And hiding example 1 of rule 1 is refused because "Hidden scenarios are turned off on this factory (Factory:Scenarios:Hidden)."

  Scenario: With hidden scenarios turned off, the pull request carries only the agent's change
    Given the factory runs in demo mode with hidden scenarios turned off
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run succeeded with 0 of 0 hidden scenarios passed
    And the branch factory/ACME-101-1 has no second commit
