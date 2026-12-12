@REQ-027
Feature: Bug-fix runs
  A bug fix is judged by a bug that is gone. The fix-bug run type reproduces
  the bug with a test first; the factory checks on its own that the hidden
  scenarios fail on the base commit and pass with the patch (fail-to-pass).

  Background:
    Given the factory runs in demo mode

  Scenario: A fix that turns the reproducing scenarios green becomes a pull request
    Given ACME-107 is refined and planned
    When I start ACME-107 with fix-bug v1
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And 1 hidden scenario reproduced the bug on the base commit
    And Bitbucket has a pull request "ACME-107: The energy screen shows NaN before any heating hours are recorded (run 1)" from factory/ACME-107-1
    And the pull request description reports the fail-to-pass check
    And the run report names the files src/Acme.Thermostat/UsageStatistics.cs and tests/Acme.Thermostat.Tests/UsageStatisticsTests.cs

  Scenario: A bug the hidden scenarios do not reproduce is not published
    Given ACME-105 is refined and planned
    When I start ACME-105 with fix-bug v1
    And the scheduler ticks
    Then the run failed, categorised "spec", because "the bug is not reproduced"
    And Bitbucket has no pull request

  # REQ-qj87 AC6: the factory writes the new steps; they need the code seam, which the canned fix does not add.
  Scenario: A scenario that needs the code seam reproduces the bug, and a fix without the seam does not fix it
    When I start refining ACME-107
    And I accept every proposal until the examples of the first rule
    And I answer "Given no heating hours are recorded, when the energy screen opens, then the average of the last week is 0 hours\nGiven the history is empty, when the energy screen opens, then the screen shows 0 h"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    And I write and approve the plan of ACME-107
    And I start ACME-107 with fix-bug v1
    And the scheduler ticks
    Then the run failed, categorised "prompt", because "2 of 2 reproducing hidden scenarios still fail with the patch"
    And Bitbucket has no pull request
