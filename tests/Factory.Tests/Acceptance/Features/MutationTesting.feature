Feature: Mutation testing of the agent's changes
  After the tests and the hidden scenarios, verification mutation-tests the source
  files the patch changed. The score goes into the run report and onto the run's page;
  a score below the run type's threshold flags the run for the reviewer, it never fails it.

  @REQ-bgg8
  Scenario: A strong score is reported without a flag
    Given the factory runs in demo mode with a mutation tester that kills 10 of 12 mutants
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And the run's page shows mutation testing "10 of 12 mutants killed (83%)"
    And the run is not flagged for its mutation score
    And the pull request description says "Mutation testing: 10 of 12 mutants killed (83%)"
    And the mutation tester was asked about src/Acme.Thermostat/Thermostat.cs with the threshold 60

  @REQ-bgg8
  Scenario: A weak score flags the run but keeps it
    Given the factory runs in demo mode with a mutation tester that kills 9 of 20 mutants
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And the run is flagged "Mutation score 45% is below the run type's threshold of 60%"
    And the run's page names the surviving mutant "src/Acme.Thermostat/Thermostat.cs:24 Arithmetic mutation survived"
    And the pull request description says "Mutation flag: Mutation score 45% is below the run type's threshold of 60%"

  @REQ-bgg8
  Scenario: Without mutation testing on this machine the run says why
    Given the factory runs in demo mode
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And the run's page shows mutation testing "not run: mutation testing is off"
    And the run is not flagged for its mutation score
