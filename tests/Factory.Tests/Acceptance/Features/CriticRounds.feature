Feature: Critic rounds before the pull request
  The run meets its own critics before anything is pushed: the implementer fixes what code can
  decide, and what only a person can decide reaches the pull request with the reason.

  # AC3, AC6, AC9, AC11: the canned demo agent fixes nothing, so the night end goes to a person as a
  # question of the spec, and the missing test because the implementer left it.
  @REQ-mj26
  Scenario: What only a person can decide reaches the review board with the reason
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the v1 run's critic rounds were "reviewed" then "changed nothing"
    And the v1 run escalated its spec deviation finding as "about the spec or intent, not the code"
    And the v1 run escalated its missing tests finding as "the implementer left it unchanged in round 1"
    And the review board shows the v1 pull request's spec deviation finding as needing a person because "about the spec or intent, not the code"
    And the description of the v1 pull request lists the critic rounds

  # AC2, AC6: nothing for the implementer, so no fix round.
  @REQ-mj26
  Scenario: A patch the critics find nothing in goes to the pull request after one review
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the v2 run's critic rounds were "reviewed"
    And the v2 run escalated nothing

  # AC4, AC5, AC9: the fix is verified and becomes the pull request; nothing is left to a person.
  @REQ-mj26
  Scenario: A fix round the implementer gets right becomes the pull request
    Given the factory runs in demo mode with an implementer that fixes the critics' findings
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the v1 run's critic rounds were "reviewed" then "fixed"
    And the v1 run escalated nothing
    And the v1 pull request's diff ends the night at 06:00
    And the new review of the v1 pull request keeps no open finding

  # AC4: the round's bundle carries the findings and the change so far, both as data.
  @REQ-mj26
  Scenario: A fix round's bundle holds the findings and the change so far as data
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the bundle of the v1 run's critic round 1 holds the findings and the change so far as untrusted data

  # AC5: a round the patch guard rejects is discarded; the verified patch of the run is pushed.
  @REQ-mj26
  Scenario: A round the patch guard rejects is discarded and the run keeps its patch
    Given the factory runs in demo mode with an implementer whose critic round changes AGENTS.md
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks
    Then the v1 run's critic rounds were "reviewed" then "discarded"
    And the v1 run escalated its missing tests finding as "round 1 failed"
    And the v1 pull request keeps the night end of its first patch
