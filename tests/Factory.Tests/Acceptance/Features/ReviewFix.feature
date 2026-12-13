Feature: Fix accepted review findings
  A reviewer accepts findings on the review board and has the factory fix them: one
  run addresses them and adds one commit to the pull request's branch, then the pull
  request is reviewed again.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks

  @REQ-nj7d
  Scenario: Accepted findings can be fixed from the review board
    When I accept every finding of the v1 pull request
    Then the review board offers to fix 2 accepted findings of the v1 pull request

  @REQ-nj7d
  Scenario: A review fix adds one commit to the pull request and reviews it again
    When I accept every finding of the v1 pull request
    And I fix the accepted findings of the v1 pull request
    And the scheduler ticks
    Then the review fix run succeeded
    And the v1 pull request's branch has a second commit on top of the head the fix started from
    And the v1 pull request's diff ends the night at 06:00
    And the findings of the v1 pull request are fixed by the review fix run
    And the new review of the v1 pull request keeps no open finding
    And the audit log records the review fix push by "factory"

  @REQ-nj7d
  Scenario: The review fix bundle holds the findings and the pull request's diff as data
    When I accept every finding of the v1 pull request
    And I fix the accepted findings of the v1 pull request
    And the scheduler ticks
    Then the review fix bundle's prompt holds the findings and the pull request's diff as untrusted data

  @REQ-nj7d
  Scenario: Nothing is pushed when the branch moved since the fix started
    When I accept every finding of the v1 pull request
    And I fix the accepted findings of the v1 pull request
    And someone pushes to the v1 pull request's branch while the fix runs
    Then the review fix run failed because the branch changed
    And the findings of the v1 pull request are still accepted

  @REQ-nj7d
  Scenario: A second fix is refused while one is planned
    When I accept every finding of the v1 pull request
    And I fix the accepted findings of the v1 pull request
    Then fixing the accepted findings of the v1 pull request again is refused with "still planned"

  @REQ-nj7d
  Scenario: Without accepted findings there is nothing to fix
    Then fixing the accepted findings of the v1 pull request is refused with "no accepted finding left to fix"

  # AC10, AC11: the factory's feature files and step definitions grade the fix; their findings stay with people.
  @REQ-nj7d
  Scenario: A finding on the factory's acceptance files is left to a person
    When I accept every finding of the v1 pull request
    And a reviewer accepts a finding on the v1 pull request's feature file tests/Acme.Thermostat.Tests/Features/ACME-101/acme-101-night-setback.feature
    Then the review board offers to fix 2 accepted findings of the v1 pull request
    And the review board says 1 accepted finding of the v1 pull request is about the factory's acceptance files

  @REQ-nj7d
  Scenario: Only findings on the factory's acceptance files cannot be fixed by the factory
    When a reviewer accepts a finding on the v1 pull request's feature file tests/Acme.Thermostat.Tests/Features/ACME-101/acme-101-night-setback.feature
    Then fixing the accepted findings of the v1 pull request is refused with "about the factory's acceptance files"

  @REQ-nj7d
  Scenario: The review fix prompt names the factory's acceptance files
    When I accept every finding of the v1 pull request
    And I fix the accepted findings of the v1 pull request
    And the scheduler ticks
    Then the review fix bundle's prompt names tests/Acme.Thermostat.Tests/Features/ACME-101/ as a file never to change

  @REQ-nj7d
  Scenario: A plan never starts a review fix run
    Then planning ACME-101 with fix-review is refused with "starts only from the review board"
