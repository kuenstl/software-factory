Feature: Factory-owned step definitions
  The check against today's code writes the step definitions the hidden scenarios
  still need, names the code they call in the spec, and the pull request carries
  the feature files and the steps (ADR-phw6).

  @REQ-qj87 @REQ-002
  Scenario: A draft whose steps the repository already binds gets no generated steps
    Given the factory runs in demo mode with the real check against today's code
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the draft has no generated step definitions and no code seam
    And the Definition of Ready holds

  @REQ-qj87 @REQ-002
  Scenario: A new phrase gets a generated step and the spec names the code seam
    Given the factory runs in demo mode with the real check against today's code
    When I start refining ACME-104
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows the version 2.5.1\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows the version 3.0.0"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the draft has generated step definitions in tests/Acme.Thermostat.Tests/Steps/Generated/ACME104Steps.cs
    And the spec names the code seam "FirmwareIsInstalled"
    And the check lists every hidden scenario as needing the code seam
    And the Definition of Ready holds
    And the audit log records the generated steps by "demo.developer"

  @REQ-qj87
  Scenario: Steps that do not build on today's code are repaired by the factory
    Given the factory runs in demo mode with the real check against today's code and a step writer whose first steps do not build
    When I start refining ACME-104
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows the version 2.5.1\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows the version 3.0.0"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the step definitions were repaired once
    And the check lists every hidden scenario as needing the code seam
    And the Definition of Ready holds

  @REQ-qj87
  Scenario: A step the generated steps leave unbound is written on a repair
    Given the factory runs in demo mode with the real check against today's code and a step writer whose first steps leave a step unbound
    When I start refining ACME-104
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows the version 2.5.1\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows the version 3.0.0"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the step definitions were repaired once
    And the check lists every hidden scenario as needing the code seam
    And the Definition of Ready holds

  @REQ-qj87
  Scenario: A step without a definition blocks approval even while the code seam is missing
    Given the factory runs in demo mode with the real check against today's code and a step writer whose every step leaves a step unbound
    When I start refining ACME-104
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows the version 2.5.1\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows the version 3.0.0"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the step definitions were repaired 2 times
    And approving is refused because "Every hidden scenario step has a binding" is missing

  @REQ-qj87
  Scenario: A warning in generated steps does not stop them from building
    Given the factory runs in demo mode with the real check against today's code and a step writer whose steps cause a warning
    When I start refining ACME-104
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows the version 2.5.1\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows the version 3.0.0"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the step definitions were repaired 0 times
    And the check lists every hidden scenario as needing the code seam
    And the Definition of Ready holds

  @REQ-qj87
  Scenario: A repository without Reqnroll gets the factory's acceptance project
    Given the factory runs in demo mode with the real check against today's code and without a Reqnroll project
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the draft has generated step definitions in tests/Acceptance/Steps/Generated/ACME101Steps.cs
    And the draft has the generated project tests/Acceptance/Acceptance.csproj
    And the check lists the scenario of "The set target applies by day" as already passing and the others as failing

  @REQ-qj87
  Scenario: A check where no hidden scenario ran blocks approval
    Given the factory runs in demo mode where no hidden scenario runs on today's code
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then approving is refused because "The hidden scenarios run on today's code" is missing

  @REQ-qj87 @REQ-013
  Scenario: The pull request carries the feature files and the step definitions
    Given the factory runs in demo mode
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run succeeded with 2 of 2 hidden scenarios passed
    And the branch factory/ACME-101-1 has a second commit "Acceptance scenarios for ACME-101"
    And that commit adds the visible and the hidden feature files of ACME-101 under tests/Acme.Thermostat.Tests/Features/ACME-101
    And the pull request description says what the acceptance commit adds

  # AC19: approval renames a new feature's hidden scenarios to the new issue's key; its steps must still grade them.
  @REQ-qj87 @REQ-037
  Scenario: The generated steps of a new feature still grade its runs after approval
    Given the factory runs in demo mode with the real check against today's code
    When I start a new feature with "Show the firmware version"
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows the version 2.5.1\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows the version 3.0.0"
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    Then the hidden scenarios are named after the new Story
    And the steps generated for the draft grade the approved feature's hidden scenarios
