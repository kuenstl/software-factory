@REQ-022
Feature: Refactoring runs
  A refactoring changes the structure of code, not its behaviour. The
  refactor run type pins the behaviour with characterisation tests first;
  the hidden scenarios check the old behaviour still holds.

  Background:
    Given the factory runs in demo mode
    And ACME-105 is refined and approved

  Scenario: A refactoring that keeps the behaviour becomes a pull request
    When I plan ACME-105 with refactor v1 to start now
    And the scheduler ticks
    Then the run succeeded with 6 of 6 hidden scenarios passed
    And Bitbucket has a pull request "ACME-105: Refactor the heating schedule into a table of periods (run 1)" from factory/ACME-105-1
    And the run report names the files src/Acme.Thermostat/HeatingSchedule.cs and tests/Acme.Thermostat.Tests/HeatingScheduleTests.cs
