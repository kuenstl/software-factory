Feature: Evidence bundle per run
  When a run ends, the factory writes one sealed zip with what the agent was given, what
  it produced, how the factory checked it and who acted on it. The run page offers it for
  download and checks that nothing in it was changed afterwards.

  @REQ-j3p3
  Scenario: A run that opened a pull request has a sealed evidence bundle
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run's evidence bundle holds context/run-1.zip, result/patch.diff, result/run-report.md, result/trajectory.jsonl, result/usage.json, verification/verification.json, verification/test-output.txt, verification/critic-rounds.json, audit.jsonl, outbound.json and manifest.json
    And the evidence manifest lists the SHA-256 of every other file in it
    And the evidence audit.jsonl holds the run's start and end, the push, the pull request and the Jira comment
    And the evidence outbound.json names the run's branch and pull request
    And the audit log records "evidence.write" for the run with the bundle's SHA-256
    And the run page shows the evidence bundle as written

  @REQ-j3p3
  Scenario: A rejected run has an evidence bundle with the patch guard's reason
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-102 with implement-ticket v2
    And the scheduler ticks
    Then the run is rejected because it "adds a skip or ignore"
    And the evidence verification.json says the run was not verified and names the patch guard's finding "adds a skip or ignore"
    And the run's evidence bundle lists nothing as missing

  @REQ-j3p3
  Scenario: The evidence bundle holds no hidden scenario text the run page does not show
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then no file of the run's evidence bundle holds a hidden scenario, and none but the context bundle and the test output holds one of its steps
    And the evidence test output is the test output the run page shows

  @REQ-j3p3
  Scenario: The download is audited and never cached
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And I download the run's evidence bundle
    Then the download is the zip run-1-evidence.zip with the recorded SHA-256 and is not cached
    And the audit log records "evidence.download" for the run by "demo.developer"

  @REQ-j3p3
  Scenario: Another site cannot record a download in a person's name
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And a page of another site asks for the run's evidence bundle and its check
    Then both requests are refused
    And the audit log records no "evidence.download" for the run

  @REQ-j3p3
  Scenario: An untouched evidence bundle is intact
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And I check the run's evidence bundle
    Then the check says the evidence bundle is intact

  @REQ-j3p3
  Scenario: A changed evidence bundle is caught and audited
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And someone changes result/patch.diff in the run's evidence bundle
    And I check the run's evidence bundle
    Then the check names run-1-evidence.zip and result/patch.diff as changed
    And the audit log records "evidence.mismatch" for the run by "demo.developer"

  @REQ-j3p3
  Scenario: An evidence bundle is written once
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And the factory writes the run's evidence bundle again
    Then the run's evidence bundle is unchanged
    And the audit log records "evidence.write" for the run once

  @REQ-j3p3
  Scenario: An evidence bundle whose write stopped before it was recorded is set aside and written again
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    And the factory stopped after writing the run's evidence bundle but before recording it
    And the factory writes the run's evidence bundle again
    And I check the run's evidence bundle
    Then the check says the evidence bundle is intact
    And the earlier files of the run's evidence bundle are kept aside
    And the audit log records "evidence.unrecorded" for the run by "factory"

  @REQ-j3p3
  Scenario: An evidence bundle that would carry a guarded secret is not stored
    Given the factory runs in demo mode guarding a secret whose value is in the ACME-102 patch
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-102 with implement-ticket v2
    And the scheduler ticks
    Then the run has no evidence bundle
    And the run page says the evidence bundle was not stored because "it would contain the value of the secret 'evidence-test-secret'"
    And the audit log records "evidence.refused" for the run by "factory"

  @REQ-j3p3
  Scenario: A run that has not ended has no evidence bundle yet
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    Then the run page says the evidence bundle is pending
    And the run's evidence bundle cannot be downloaded

  @REQ-j3p3
  Scenario: The review board names the evidence of the run that opened the pull request
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the review board names the run's evidence by the first 12 characters of its SHA-256

  @REQ-j3p3
  Scenario: The evidence bundle holds the critic rounds and what they left to a person
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and planned
    When I start ACME-101 with implement-ticket v1
    And the scheduler ticks
    Then the evidence critic-rounds.json holds the rounds "reviewed" then "changed nothing"
    And the evidence critic-rounds.json holds every escalation of the run with why a person must decide it
    And the evidence manifest marks critic-rounds.json as untrusted
