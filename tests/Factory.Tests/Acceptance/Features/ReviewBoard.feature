Feature: Risk-based review of factory pull requests
  Split each factory pull request into hunks, tier them by risk zone and
  reviewer, keep only the findings two independent passes agree on, and post
  them to Bitbucket when a person says so.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1 and v2
    And the scheduler ticks

  @REQ-007
  Scenario: The hunks of a pull request are sorted by risk
    # The four feature files are the pull request's acceptance commit (REQ-qj87 AC10).
    Then the review of the v1 pull request lists 7 hunks with the tiers high, medium, medium, low, low, low and low
    And the hunk that changes EffectiveTarget has the method EffectiveTarget as its context

  @REQ-007
  Scenario: The reviewer can raise a hunk above its risk zone
    Then the hunk that declares NightEnd in the v1 pull request is high, raised by the reviewer above the zone "Production code."
    And the reviewer classified it high

  @REQ-007
  Scenario: The reviewer cannot lower a hunk below its risk zone
    Then the hunk that changes EffectiveTarget in the v1 pull request is medium from the zone "Production code."
    And the reviewer classified that hunk low

  @REQ-007
  Scenario: Only findings both passes agree on are kept
    Then the v1 pull request has 2 findings kept and 1 dropped
    And the v2 pull request has 0 findings kept and 1 dropped

  @REQ-007
  Scenario: A kept finding carries the lower confidence of the two passes
    Then the v1 pull request shows its spec deviation with high confidence and its missing test with medium confidence

  @REQ-007
  Scenario: The reviewer never sees how the patch was written
    Then every reviewer session got the hunk, its context, the spec section and the acceptance criteria
    And no reviewer session got the run report

  @REQ-007
  Scenario: Nothing is posted without an explicit action
    Then Bitbucket has no comment on the v1 pull request

  @REQ-007
  Scenario: Accepted findings are posted as line comments
    When I accept every finding of the v1 pull request
    And I post the accepted findings
    Then Bitbucket has 2 line comments on the v1 pull request
    And the comment on src/Acme.Thermostat/Thermostat.cs line 13 starts with "Major:"
    And the audit log records 2 Bitbucket comments by "demo.developer"
    And the findings of the v1 pull request are posted

  @REQ-007
  Scenario: A finding on a line the diff does not show becomes a general comment naming the line
    Given the first finding of the v1 pull request points at line 9999 of its file
    When I accept every finding of the v1 pull request
    And I post the accepted findings
    Then the v1 pull request has one general comment, which names the file and line 9999
    And the findings of the v1 pull request are posted

  @REQ-007
  Scenario: A dismissed finding is not posted
    When I dismiss the first finding of the v1 pull request
    And I accept the other findings of the v1 pull request
    And I post the accepted findings
    Then Bitbucket has 1 line comment on the v1 pull request

  @REQ-007
  Scenario: The review board shows the pull requests and their findings
    Then the review board lists the v1 and the v2 pull request
    And the review board shows the reason of each kept finding
