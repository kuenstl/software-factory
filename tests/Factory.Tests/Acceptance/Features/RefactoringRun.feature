@REQ-022
Feature: Refactoring runs
  A refactoring changes the structure of code, not its behaviour. The
  refactor run type pins the behaviour with characterisation tests first;
  the factory checks on its own that the agent's tests and the hidden
  scenarios pass on the base commit and with the patch (pass-to-pass).

  Background:
    Given the factory runs in demo mode

  Scenario: A refactoring that keeps the behaviour becomes a pull request
    Given ACME-105 is refined and planned
    When I start ACME-105 with refactor v1
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And Bitbucket has a pull request "ACME-105: Refactor the heating schedule into a table of periods (run 1)" from factory/ACME-105-1
    And the pull request description reports the pass-to-pass check
    And the run report names the files src/Acme.Thermostat/HeatingSchedule.cs and tests/Acme.Thermostat.Tests/HeatingScheduleTests.cs

  Scenario: A hidden scenario that does not hold on today's code stops the refactoring
    When I start refining ACME-105
    And I accept every proposal until the examples of the first rule
    # The second example, the hidden one, is wrong: at 09:00 today's schedule gives 18 °C.
    And I answer "Given a base target of 20 °C, when it is Monday 07:00, then the scheduled target is 20 °C\nGiven a base target of 20 °C, when it is Monday 09:00, then the scheduled target is 20 °C"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    And I write and approve the plan of ACME-105
    And I start ACME-105 with refactor v1
    And the scheduler ticks
    Then the run failed, categorised "spec", because "does not describe today's behaviour"
    And Bitbucket has no pull request

  Scenario: Tests that do not hold on today's code stop the refactoring
    # Every hidden scenario holds today, but the canned patch's new tests reproduce the bug of ACME-107.
    When I start refining ACME-107
    And I accept every proposal until the examples of the first rule
    And I answer "Given 4 hours are recorded on each of 3 days, when the energy screen opens, then the average of the last week is 4 hours\nGiven 2 hours are recorded on each of 7 days, when the energy screen opens, then the average of the last week is 2 hours"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    And I write and approve the plan of ACME-107
    And I start ACME-107 with refactor v1
    And the scheduler ticks
    Then the run failed, categorised "prompt", because "do not pin today's behaviour"
    And Bitbucket has no pull request
