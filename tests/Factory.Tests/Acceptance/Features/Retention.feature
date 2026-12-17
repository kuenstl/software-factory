@REQ-h8t7
Feature: Retention of run data
  The files of a run (its context bundle, trajectory and evidence bundle) are removed a
  configured number of days after the run ended, so the data folder does not grow for ever.
  The run, its result and the audit log stay.

  Scenario: The files of an old run are removed and the run stays readable
    Given the factory runs in demo mode keeping run files for 30 days
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And 31 days pass
    And the factory removes the files of old runs
    Then the run's context bundle, trajectory and evidence bundle are gone
    And the run page still shows the run's summary and patch
    And the run page shows the evidence as removed, with the SHA-256 it had
    And downloading the run's evidence bundle is not found
    And the audit log records "run.data.remove" for the run with the SHA-256 it had

  Scenario: A run younger than the retention time keeps its files
    Given the factory runs in demo mode keeping run files for 30 days
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And 29 days pass
    And the factory removes the files of old runs
    Then the run page shows the evidence bundle as written

  Scenario: Without a retention time nothing is removed
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And 400 days pass
    And the factory removes the files of old runs
    Then the run page shows the evidence bundle as written
