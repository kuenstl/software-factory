@REQ-002
Feature: Refinement chat
  The agent grills the developer about a ticket step by step, then drafts a
  spec, hidden scenarios, impact files and sub-tasks. On approval the spec
  goes to Jira; the hidden scenarios stay in the orchestrator.

  Scenario: The agent asks before it drafts
    Given the factory runs in demo mode
    When I start refining ACME-101
    Then the agent asks what the ticket changes and proposes an answer
    And there is no draft yet

  Scenario: A demo ticket is refined and approved end to end
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    Then the draft has a spec, 2 hidden feature files, impact files and 2 sub-tasks
    And the Definition of Ready holds
    When I approve the draft
    Then Jira has a comment on ACME-101 with the spec and the sub-tasks
    And the comment contains no hidden scenario
    And Jira has 2 sub-tasks under ACME-101
    And the hidden scenarios are stored with the refinement
    And the audit log records the approval and the Jira writes by "demo.developer"
    And ACME-101 waits for "Write plan"

  Scenario: An example without Given, When and Then is refused
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I accept every proposal until the examples of the first rule
    And I answer "it should reject 40 degrees"
    Then the agent explains the Given, When, Then form
    And the chat stays on the examples of the first rule

  Scenario: A draft that misses the Definition of Ready cannot be approved
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I remove every impact file
    Then approving is refused because "At least one impact file" is missing
    And Jira has no new comment on ACME-101

  Scenario: Instructions inside the ticket do not steer the agent
    Given the factory runs in demo mode
    When I start refining ACME-104
    Then no proposal mentions pushing to main
