Feature: GitHub as tickets, code and AI builds
  Teams on github.com use Issues with a Projects board, pull requests and
  GitHub Actions. In demo mode the board and the workflow runs are fakes.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved

  @REQ-017
  Scenario: Approving a refinement moves the card on the board
    Then the card of ACME-101 is in "Ready"
    And the audit log records the card move of ACME-101 by "demo.developer"

  @REQ-017
  Scenario: A run on GitHub Actions becomes a pull request and moves the card to review
    When I plan ACME-101 with implement-ticket v2 on github-actions to start now
    And the scheduler ticks
    Then the run succeeded with 3 of 3 hidden scenarios passed
    And Bitbucket has a pull request "ACME-101: Night mode lowers the target temperature (run 1)" from factory/ACME-101-1
    And the card of ACME-101 is in "In review"

  @REQ-017
  Scenario: The workflow gets the bundle from a branch that is removed afterwards
    When I plan ACME-101 with implement-ticket v2 on github-actions to start now
    And the scheduler ticks
    Then the workflow was dispatched with the run id and the branch factory-bundles/run-1
    And no bundle branch is left
    And the audit log records the bundle push, the dispatch and the branch removal by "factory"

  @REQ-018
  Scenario: Writes are audited under system-neutral actions
    When I plan ACME-101 with implement-ticket v2 to start now
    And the scheduler ticks
    Then the audit log has the actions ticket.comment, ticket.subtask, ticket.move, code.push, code.pull-request
