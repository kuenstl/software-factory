@REQ-021
Feature: Source mirror of the Bitbucket repository
  Outside demo mode the orchestrator keeps a working copy of the team's
  repository. It fetches the base branch before every run and review, so
  agents start from the current code and never hold a token.

  Scenario: The mirror follows the base branch
    Given Bitbucket holds the demo repository on main
    And the source mirror was refreshed
    When a teammate pushes docs/new.md to main
    And the source mirror is refreshed
    Then the mirror is at the remote's head of main
    And the mirror's working tree has docs/new.md

  Scenario: Leftovers in the mirror are removed
    Given Bitbucket holds the demo repository on main
    And the source mirror was refreshed
    And someone left stray.txt in the mirror
    When the source mirror is refreshed
    Then the mirror's working tree has no stray.txt

  # AC8: the refinement agent holds the mirror while it reads.
  Scenario: A refresh waits while the mirror is held
    Given Bitbucket holds the demo repository on main
    And the source mirror was refreshed
    And the mirror is held
    When a teammate pushes docs/new.md to main
    And a refresh of the source mirror starts
    Then the mirror's working tree has no docs/new.md
    When the hold ends
    Then the refresh finishes at the remote's head of main
    And the mirror's working tree has docs/new.md

  Scenario: A branch name that looks like an option is refused
    Given Bitbucket holds the demo repository on main
    When the source mirror is refreshed for branch --upload-pack=evil
    Then the refresh is refused before git runs
