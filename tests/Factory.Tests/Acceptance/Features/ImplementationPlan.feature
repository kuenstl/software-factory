@REQ-034
Feature: Implementation plan and plan review
  Station 2 turns an approved spec into a plan of small, sized and risk-tagged
  tasks. Code checks the plan against five checks, the same result every time;
  then a person approves it. A plan error costs minutes to fix, the same error
  in code costs hours.

  Background:
    Given the factory runs in demo mode

  Scenario: The plan of an approved spec passes the five checks and is approved
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then the plan has 2 tasks
    And all five checks of the plan pass
    And task 1 covers rule 1, names "src/Acme.Thermostat/Thermostat.cs" and has the risk Medium
    And the plan holds the research findings
    When I approve the plan
    Then the plan is approved by "demo.developer"
    And the audit log records "plan.write" and "plan.approve" for ACME-101

  Scenario: A task that is too large fails the size check until it is split
    Given ACME-104 is refined and approved
    When I write the plan of ACME-104
    Then check 3 "Each task fits one context window and one commit" fails because "Task 1 is size L: split it"
    And approving the plan is refused because of check 3
    When I split task 1 of the plan
    Then the plan has 3 tasks
    And all five checks of the plan pass

  Scenario: An uncovered rule and an open question block the approval
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I remove task 2 and add the open question "Does 06:00 still count as night?"
    Then check 1 "Every acceptance scenario maps to a task" fails because "Rule 2 "The set target applies by day" has no task"
    And check 5 "Risk, rollback and out of scope are written down, and no open question is left" fails because "1 open question is left: answer it on the plan"
    And approving the plan is refused because of check 1 and check 5

  # REQ-034 AC7: the refinement is approved and takes no more answers, so the question is answered on the plan.
  Scenario: An open question is answered on the plan and becomes a decision of its plan.md
    Given the planning agent records its prompts
    And ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I add the open question "Does 06:00 still count as night?"
    Then check 5 "Risk, rollback and out of scope are written down, and no open question is left" fails because "1 open question is left: answer it on the plan"
    When I answer open question 1 with "No, the day starts at 06:00."
    Then all five checks of the plan pass
    And the plan's plan.md holds the decision "Does 06:00 still count as night?" with "No, the day starts at 06:00."
    And the audit log records "plan.answer" for ACME-101
    When I write the plan of ACME-101 again
    Then the planning agent was given the decision "Does 06:00 still count as night?"
    And the plan keeps the decision "Does 06:00 still count as night?"

  Scenario: The approved plan is the run's plan.md
    Given ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run's bundle holds plan.md with "## Task 1: Lower the effective target between 22:00 and 06:00"
    And the run's prompt holds the plan as untrusted data
    And the run's impact files are the files of the plan's tasks, each once

  Scenario: Research finds the files; the refinement names none
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then the planning agent was given no impact files
    And every task of the plan names its files

  Scenario: Writing a plan shows its step and can be cancelled
    Given the planning agent waits at each step
    And ACME-101 is refined and approved
    When I start writing the plan of ACME-101
    Then the plan page of ACME-101 shows the step "Research"
    When the planning agent finishes its step
    Then the plan page of ACME-101 shows the step "Plan"
    When I cancel writing the plan of ACME-101
    Then writing the plan is refused with "Writing the plan was cancelled; no plan was written."
    And the plan page of ACME-101 shows neither a plan nor a step
    And the audit log records "plan.cancel" for ACME-101

  Scenario: Each task's risk names its zone and file
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then the plan page of ACME-101 shows task 1 at Medium risk because of "Production code." in "src/Acme.Thermostat/Thermostat.cs"

  # REQ-034 AC18 (ADR-ky3x): a question noticed after approval is answered on the plan once the approval is withdrawn.
  Scenario: An approval is withdrawn to answer an open question noticed after approval
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve the plan, which starts its run
    Then Jira has 2 sub-tasks under ACME-101
    When I withdraw the approval of the plan
    Then the plan is a draft again
    And the plan's run was cancelled before it started
    When I add the open question "Does 06:00 still count as night?"
    And I answer open question 1 with "No, the day starts at 06:00."
    And I approve the plan
    Then the plan is approved by "demo.developer"
    And Jira has 2 sub-tasks under ACME-101
    And the plan's plan.md holds the decision "Does 06:00 still count as night?" with "No, the day starts at 06:00."
    And the audit log records "plan.unapprove" and "plan.answer" for ACME-101

  # REQ-034 AC18 (ADR-v4w9): a plan written again after its approval was withdrawn writes sub-issues for its new tasks.
  Scenario: Approving a withdrawn plan again writes sub-issues for its new tasks and lists the old ones
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve the plan, which starts its run
    Then Jira has 2 sub-tasks under ACME-101
    When I withdraw the approval of the plan
    And I rename task 2 to "Show the night setback on the display"
    And I approve the plan
    Then Jira has 3 sub-tasks under ACME-101
    And the plan lists 1 sub-task as no longer in the plan
    And the audit log of the approval names the sub-task no longer in the plan

  # REQ-034 AC18 (ADR-p72h): the withdrawal and the start of the waiting run decide in one write.
  Scenario: A run whose plan's approval is withdrawn while the night runner starts it does not start
    Given the night runner checks the open pull requests before it starts a run
    And ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve the plan, which starts its run
    And the approval of the plan is withdrawn while the night runner checks the open pull requests
    Then the night runner started no run
    And the plan's run was cancelled before it started

  # REQ-034 AC5 (ADR-p72h): a withdrawn spec's plan is not approved, so it writes nothing to the tracker.
  Scenario: The plan of a withdrawn spec is not approved
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I withdraw the approval of the spec of ACME-101
    Then approving the plan is refused because "approve the spec again first"
    And Jira has 0 sub-tasks under ACME-101

  Scenario: A plan whose spec is withdrawn while it is written is not saved
    Given the planning agent waits at each step
    And ACME-101 is refined and approved
    When I start writing the plan of ACME-101
    And I withdraw the approval of the spec of ACME-101
    And the planning agent finishes both steps
    Then writing the plan is refused with "The spec's approval was withdrawn while the plan was written; no plan was saved."
    And ACME-101 has no plan

  # REQ-034 AC16 (ADR-d6mj): sub-issues are written when the plan is approved, from its tasks.
  Scenario: Approving a plan creates one sub-task per task
    Given ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then Jira has 0 sub-tasks under ACME-101
    And the plan says approving creates 2 sub-tasks, one per task
    When I approve the plan
    Then Jira has 2 sub-tasks under ACME-101
    And each sub-task under ACME-101 is titled with a task of the plan and names its rules, files and check
    And the plan lists the keys of its 2 sub-tasks
    And the audit log records 2 "jira.subtask" writes for ACME-101

  Scenario: A plan with fewer tasks than minTasks creates no sub-task
    Given the factory runs in demo mode where a plan needs 3 tasks for sub-issues
    And ACME-101 is refined and approved
    When I write the plan of ACME-101
    Then the plan says approving creates no sub-task because it has 2 tasks, fewer than 3
    When I approve the plan
    Then Jira has 0 sub-tasks under ACME-101
    And the plan is approved by "demo.developer"

  Scenario: Sub-issues from rules are the draft's sub-tasks, one per rule
    Given the factory runs in demo mode where sub-issues come from rules
    And ACME-101 is refined and approved
    When I write the plan of ACME-101
    And I approve the plan
    Then Jira has 2 sub-tasks under ACME-101
    And each sub-task under ACME-101 is titled with its rule's name and what the rule requires

