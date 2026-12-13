@REQ-012
Feature: Patch guard
  Every patch is checked before it is pushed. What the guard cannot read it
  rejects, because git apply could still apply it.

  Scenario Outline: A patch the guard cannot fully check is rejected
    Given a patch that <change>
    When the patch guard checks it for the implement-ticket run type
    Then the patch is rejected because it "<reason>"

    Examples:
      | change                                                 | reason                         |
      | changes factory/run-types.yaml without git headers     | is not part of a git diff      |
      | changes a test file as a binary patch                  | as a binary patch              |
      | moves a test file out of the tests                     | which is not a test file       |
      | creates a symbolic link                                | a symbolic link                |
      | changes .git/config                                    | which is git metadata          |
      | changes src/AGENTS.md                                  | under the protected path       |
      | changes Directory.Build.props                          | under the protected path       |
      | changes tests/ci.runsettings                           | under the protected path       |

  Scenario: A build setting that switches tests off is rejected
    Given a patch that switches the tests off in src/Acme.Thermostat/Acme.Thermostat.csproj
    When the patch guard checks it for the implement-ticket run type
    Then the patch is rejected because it "changes which tests run in src/Acme.Thermostat/Acme.Thermostat.csproj"

  Scenario: A wait added to a test is flagged
    Given a patch that adds Thread.Sleep to a test
    When the patch guard checks it for the implement-ticket run type
    Then the patch is flagged because it "adds a wait in tests/Acme.Thermostat.Tests/ThermostatTests.cs"
    And the patch is not rejected

  # REQ-qj87 AC23: the agent binds its own acceptance tests in the step folder, as its prompt asks; no finding.
  @REQ-qj87
  Scenario: Step definitions the agent adds for its own scenarios are no finding
    Given a patch that changes tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs
    When the patch guard checks it for the implement-ticket run type
    Then the patch guard finds nothing

  # REQ-nj7d AC12: a review fix may drop a check from a test its own pull request added, when a reviewer asks.
  @REQ-nj7d
  Scenario: A review fix that removes an assertion from the pull request's own test is flagged
    Given a patch that removes an assertion from tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs
    When the patch guard checks it for a review fix of a pull request that added tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs
    Then the patch is flagged because it "removes 1 assertion line(s) from tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs, a test this pull request added"
    And the patch is not rejected

  @REQ-nj7d
  Scenario: A review fix that removes an assertion from an older test is rejected
    Given a patch that removes an assertion from tests/Acme.Thermostat.Tests/ThermostatTests.cs
    When the patch guard checks it for a review fix of a pull request that added tests/Acme.Thermostat.Tests/Steps/BoostSteps.cs
    Then the patch is rejected because it "removes 1 assertion line(s) from tests/Acme.Thermostat.Tests/ThermostatTests.cs"

  Scenario: A clean patch passes
    Given a patch that changes src/Acme.Thermostat/Thermostat.cs
    When the patch guard checks it for the implement-ticket run type
    Then the patch guard finds nothing
