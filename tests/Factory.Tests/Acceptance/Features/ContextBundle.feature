@REQ-011
Feature: Context bundle
  The single input an executor receives: a folder and a zip with the task,
  the approved spec, the rendered prompt, the impact files, run.json and the
  run type's skills. Never the hidden scenarios, never a token.

  Scenario: A bundle for a demo ticket is produced and validated
    Given the demo ticket ACME-101 with an approved spec and hidden scenarios
    When the orchestrator builds the bundle of run 7 with implement-ticket v2
    Then the bundle holds task.md, spec.md, plan.md, prompt.md, impact-files.txt, run.json and skills/
    And run.json names run 7, ticket ACME-101, run type implement-ticket, prompt version v2 and the factory/ commit
    And the bundle passes validation

  Scenario: Hidden scenarios never reach the bundle
    Given the demo ticket ACME-101 with an approved spec and hidden scenarios
    When the orchestrator builds the bundle of run 7 with implement-ticket v2
    Then no file in the bundle or its zip contains a hidden scenario

  Scenario: A bundle that leaks a hidden scenario fails validation
    Given the demo ticket ACME-101 with an approved spec and hidden scenarios
    And the spec quotes a hidden scenario word for word
    When the orchestrator builds the bundle of run 7 with implement-ticket v2
    Then building is refused because the bundle contains a hidden scenario
    And no bundle is stored for run 7

  Scenario: A stored bundle is replayed unchanged
    Given the demo ticket ACME-101 with an approved spec and hidden scenarios
    And the orchestrator built the bundle of run 7 with implement-ticket v2
    When the bundle of run 7 is loaded for replay
    Then the replayed bundle equals the one built

  Scenario: A tampered bundle is not replayed
    Given the demo ticket ACME-101 with an approved spec and hidden scenarios
    And the orchestrator built the bundle of run 7 with implement-ticket v2
    And someone changes the zip of run 7
    When the bundle of run 7 is loaded for replay
    Then loading is refused because the checksum does not match

  Scenario: No bundle is built from an invalid configuration
    Given the demo ticket ACME-101 with an approved spec and hidden scenarios
    And the factory configuration has a problem
    When the orchestrator builds the bundle of run 7 with implement-ticket v2
    Then building is refused with the configuration problems
