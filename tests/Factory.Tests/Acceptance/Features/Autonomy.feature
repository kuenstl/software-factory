@REQ-020
Feature: Autonomy levels
  Each run type says how far the factory takes a run on its own: only a
  report, a verified branch, or a pull request with review. Merging is
  always a person's decision.

  Scenario: At autonomy branch a verified patch stays on a branch
    Given the factory runs in demo mode where implement-ticket runs at autonomy branch
    And ACME-101 is refined and approved
    When I plan ACME-101 with implement-ticket v2 to start now
    And the scheduler ticks
    Then the run succeeded with 3 of 3 hidden scenarios passed
    And Bitbucket has the branch factory/ACME-101-1
    And Bitbucket has no pull request
    And Jira has a comment on ACME-101 naming the branch factory/ACME-101-1

  Scenario: At autonomy report no spec is needed and a change to the code is rejected
    Given the factory runs in demo mode where implement-ticket runs at autonomy report
    When I plan ACME-101 with implement-ticket v2 to start now
    And the scheduler ticks
    Then the run is rejected because it "runs at autonomy report, which allows no changes"
    And Bitbucket has no pull request
