Feature: Factory pull requests checked against the current main
  The review board says whether a factory pull request is behind main and
  whether it still merges, before anyone reads its diff (REQ-s7r2).

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks

  @REQ-s7r2
  Scenario: A pull request on today's main is up to date
    Then the v1 pull request is up to date with main

  @REQ-s7r2
  Scenario: A pull request behind main that still merges
    Given main gets a commit that adds a file nobody changed
    Then the v1 pull request is 1 commit behind main and merges cleanly

  @REQ-s7r2
  Scenario: A pull request that conflicts with main names the files
    Given main gets a commit that deletes the first source file of the v1 pull request
    Then the v1 pull request is 1 commit behind main and conflicts in that file

  @REQ-s7r2
  Scenario: The check is available on the API and refuses other pull requests
    Then GET /api/review/pull-requests/<v1>/main answers UpToDate
    And GET /api/review/pull-requests/999/main answers 404
