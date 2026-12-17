@REQ-003
Feature: Runs start by themselves
  Nobody picks a run type to start an ordinary run. The Jira issue type picks
  it when the plan is written, the person can change it on the draft, and
  approving the plan starts the run. Report runs start with one button.

  Background:
    Given the factory runs in demo mode

  @REQ-034 @REQ-010
  Scenario: Approving the plan of a story starts an implement-ticket run
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then the plan starts the run type implement-ticket
    When I approve and start the plan
    Then the plan is now approved by "demo.developer"
    And one run of ACME-101 is planned with implement-ticket v4 on the fake executor
    And the run belongs to the plan

  @REQ-034 @REQ-010 @REQ-027
  Scenario: The plan of a bug starts a fix-bug run
    Given ACME-107 is refined and approved
    When I write the plan of ACME-107
    Then the plan starts the run type fix-bug
    When I approve and start the plan
    Then one run of ACME-107 is planned with fix-bug v1 on the fake executor

  @REQ-034
  Scenario: A person changes the run type of the draft before approving it
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I change the plan's run type to refactor
    And I approve and start the plan
    Then one run of ACME-101 is planned with refactor v1 on the fake executor
    And the audit log records "plan.runtype" for ACME-101

  @REQ-034
  Scenario: A report run type cannot be chosen for a plan
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then changing the plan's run type to triage is refused

  Scenario: Approving twice does not start a second run
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    Then approving the plan again is refused
    And 1 run is planned

  Scenario: A refused start leaves the plan approved and can be tried again
    Given ACME-101 is refined and approved
    And the night already holds its limit of runs
    When I write the plan of ACME-101
    And I approve and start the plan
    Then the start is refused because "the limit is"
    And the plan is now approved by "demo.developer"
    When the night's runs are removed
    And I start the plan's run again
    Then one run of ACME-101 is planned with implement-ticket v4 on the fake executor

  @REQ-028
  Scenario: A triage starts with one button and needs no plan
    When I press the button triage for ACME-103
    Then one run of ACME-103 is planned with triage v1 on the fake executor

  Scenario: A run type that needs a plan has no button
    When I press the button implement-ticket for ACME-101
    Then the button is refused because "starts when its plan is approved"

  Scenario: A Prompt lab version joins the run its plan's approval started
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And I start ACME-101 with implement-ticket v1
    Then 2 runs are planned in one experiment group

  @REQ-006
  Scenario: A failed run is run again with the same run type, prompt version and executor
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And the plan's run ends Failed
    And I run the failed run again
    Then 2 runs of ACME-101 exist
    And the new run of ACME-101 is planned with implement-ticket v4 on the fake executor
    And the new run belongs to the plan
    And the audit log records "run.again" for the new run

  @REQ-004
  Scenario: A cancelled run is run again
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And the plan's run ends Cancelled
    And I run the cancelled run again
    Then 2 runs of ACME-101 exist
    And the new run of ACME-101 is planned with implement-ticket v4 on the fake executor
    And the audit log records "run.again" for the new run

  Scenario: Only a failed or cancelled run can be run again
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And I run the plan's run again
    Then running it again is refused because "did not fail and was not cancelled"

  Scenario: A failed run is not run again while another run of its ticket waits
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And the plan's run ends Failed
    And I run the failed run again
    And I run the failed run again
    Then running it again is refused because "is still planned or running"

  @REQ-006
  Scenario: A person stops a planned run before it starts
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And I stop the plan's run
    Then the plan's run is stopped with the summary "Not started: demo.developer stopped the run."
    And the stopped run's report counts as read
    And the audit log records "run.stop" for the stopped run
    And the night starts no run

  @REQ-006
  Scenario: A stopped run is run again
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And I stop the plan's run
    And I run the cancelled run again
    Then 2 runs of ACME-101 exist
    And the new run of ACME-101 is planned with implement-ticket v4 on the fake executor

  @REQ-006
  Scenario: A run that has ended cannot be stopped
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve and start the plan
    And the plan's run ends Failed
    Then stopping the plan's run is refused because "has already ended"
