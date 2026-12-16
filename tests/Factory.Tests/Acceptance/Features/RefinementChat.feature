@REQ-002
Feature: Refinement chat
  The agent grills the developer about a ticket step by step, then drafts a
  spec, visible and hidden scenarios and sub-tasks. On approval the spec
  goes to Jira; the hidden scenarios stay in the orchestrator. Sub-tasks are
  written when the plan is approved (REQ-034, ADR-d6mj).

  Scenario: The agent asks before it drafts
    Given the factory runs in demo mode
    When I start refining ACME-101
    Then the agent asks what the ticket changes and proposes an answer
    And there is no draft yet

  Scenario: A demo ticket is refined and approved end to end
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    Then the draft has a spec, 2 visible and 2 hidden feature files and 2 sub-tasks
    And approving is refused because "The hidden scenarios are checked against today's code" is missing
    When I check the draft against today's code
    Then the Definition of Ready holds
    When I approve the draft
    Then Jira has a comment on ACME-101 with the spec that says sub-tasks follow with the plan
    And the comment contains no hidden scenario
    And Jira has 0 sub-tasks under ACME-101
    And each sub-task of the draft is titled with its rule's name and what the rule requires
    And the hidden scenarios are stored with the refinement
    And the audit log records the approval and the Jira writes by "demo.developer"
    And ACME-101 waits for "Write plan"

  Scenario: An example without Given, When and Then is refused
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I accept every proposal until the examples of the first rule
    And I answer "Given a target of 20 °C, it rejects 40 °C"
    Then the agent explains the Given, When, Then form
    And the chat stays on the examples of the first rule

  Scenario: A draft that misses the Definition of Ready cannot be approved
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the rules
    And I move on
    And I accept every proposal until the draft is ready
    Then approving is refused because "Every open question is answered" is missing
    And Jira has no new comment on ACME-101

  Scenario: A draft sent back returns to the rules with the reason
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I send the draft back because "A rule for holidays is missing"
    Then the chat is back at the rules with the idea, the why and the decisions kept
    And the agent's question names the reason "A rule for holidays is missing"
    And the audit log records the send-back by "demo.developer"
    When I accept every proposal until the draft is ready
    Then the draft has a spec, 2 visible and 2 hidden feature files and 2 sub-tasks
    And Jira has no new comment on ACME-101

  Scenario: The check against today's code lists what already holds and lets a real change through
    Given the factory runs in demo mode with the real check against today's code
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the check lists the scenario of "The set target applies by day" as already passing and the others as failing
    And the Definition of Ready holds
    And the audit log records the scenario check by "demo.developer"

  Scenario: A draft whose scenarios all pass today is approved only as a refactoring
    Given the factory runs in demo mode with the real check against today's code
    When I start refining ACME-105
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then approving is refused because "A hidden scenario fails on today's code" is missing
    When I mark the draft as a refactoring
    Then the Definition of Ready holds

  Scenario: A checked draft whose hidden scenario has a step without a binding is not approved
    Given the factory runs in demo mode with the real check against today's code and a step writer that writes nothing
    When I start refining ACME-104
    And I accept every proposal until the examples of the first rule
    And I answer "Given firmware 2.5.1 is installed, when the status screen opens, then it shows \"2.5.1\"\nGiven firmware 3.0.0 is installed, when the status screen opens, then it shows \"3.0.0\""
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then the check lists every hidden scenario as unbound
    And approving is refused because "Every hidden scenario step has a binding" is missing

  # ADR-k99k: without a check the draft is not ready; a changed draft needs a new check.
  Scenario: A draft is approved only after a check of its current hidden scenarios
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    Then approving is refused because "The hidden scenarios are checked against today's code" is missing
    When I check the draft against today's code
    Then the Definition of Ready holds
    When I show the hidden example of the first rule
    Then approving is refused because "The hidden scenarios are checked against today's code" is missing
    And Jira has no new comment on ACME-101

  # AC35, ADR-mj3n: with the automatic check on, the factory checks a ready draft once per version of its hidden scenarios.
  Scenario: The factory checks a ready draft against today's code on its own
    Given the factory runs in demo mode with the automatic check against today's code
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And the factory looks for drafts to check
    Then the Definition of Ready holds
    And the audit log records the scenario check by "factory"
    When the factory looks for drafts to check
    Then the factory starts no check
    When I show the hidden example of the first rule
    And the factory looks for drafts to check
    Then the Definition of Ready holds

  Scenario: A draft is not sent back without a reason
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    Then sending the draft back without a reason is refused
    And the draft is still ready to approve

  Scenario: The refinement ends with the examples and asks for no files
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I accept every proposal until the draft is ready
    Then no question asked for files
    And the Definition of Ready does not ask for impact files

  Scenario: Instructions inside the ticket do not steer the agent
    Given the factory runs in demo mode
    When I start refining ACME-104
    Then no proposal mentions pushing to main

  Scenario: The agent grills in rounds before it proposes the rules
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the rules
    Then the agent asks a round of 2 numbered questions with recommended answers
    And the answer box proposes "yes" for each question
    When I answer "1. yes\n2. no, only on weekdays"
    Then the decisions of the rules step are recorded
    And the agent proposes the rules

  # ADR-k2d5: an alternative with its consequence where the decision is a real trade-off.
  Scenario: A question with a real trade-off offers an alternative, and the spec says what it was chosen over
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the rules
    Then the question "Weekends" offers the alternative "Only on weekdays" with its consequence
    And the question "Boundaries" offers no alternative
    When I answer "1. yes\n2. Only on weekdays"
    And I accept every proposal until the draft is ready
    Then the spec lists the decision "Weekends: Only on weekdays (instead of: Yes, every day of the week.)"

  Scenario: A reply that answers no question of the round is refused
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the rules
    And I answer "maybe later"
    Then the agent explains how to answer a round
    And the round stays open

  Scenario: Moving on turns the round into open questions that block approval
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the rules
    And I move on
    And I accept every proposal until the draft is ready
    Then the spec lists 2 open questions
    And approving is refused because "Every open question is answered" is missing
    When I accept the recommendation of every open question
    Then the spec lists the answers under "Decisions"
    When I check the draft against today's code
    Then the Definition of Ready holds

  # AC23 (ADR-0053): the agent writes the rules and examples; the developer gives input, not specs.
  Scenario: The agent writes the rules and takes changes said in plain words
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I accept every proposal until the rules
    Then the agent's turn shows the rules it proposes
    When I answer "also reject targets while the child lock is on"
    Then the chat stays on the rules
    And the agent proposes the rules again with a rule for "the child lock is on"
    When I answer "Looks right"
    Then the agent's turn shows the examples it proposes for the first rule

  Scenario: The agent writes the examples and the developer takes them with yes
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I accept every proposal until the examples of the first rule
    And I answer "yes"
    Then the first rule has the examples the agent proposed

  # AC24: the agent's turn reads a refreshed source mirror, even before any run or review made it.
  Scenario: The agent reads a refreshed source mirror
    Given the factory runs in demo mode
    And the source mirror does not exist yet
    When I start refining ACME-102
    Then the source mirror exists

  # AC25 (ADR-0073): the agent reads the code before its first question, and again at the rules.
  Scenario: The agent reads the code before it asks and again for the rules
    Given the factory runs in demo mode
    When I start refining ACME-101
    Then the side column lists what is already there and what is to change
    And the code was read before the first question
    When I accept every proposal until the rules
    Then the code was read again for the rules

  # AC29 (ADR-0082): while the agent works, the chat says what it is doing instead of a bare "Thinking…".
  Scenario: The chat says what the agent is doing
    Given the factory runs in demo mode
    When I start refining ACME-101 while the chat follows the agent
    Then the chat says "Thinking about the next question" after 2 tool uses

  # AC33 (ADR-gzq6): starting over takes the first read of the code again while nothing it read has changed.
  Scenario: Starting over reads the code again only when something it read has changed
    Given the factory runs in demo mode with an agent that counts its reads of the code
    When I start refining ACME-101
    And I accept every proposal until the rules
    And I start over
    Then the agent read the code 2 times
    And the side column lists what is already there and what is to change
    And the code was read before the first question
    When I add the file "notes.md" with "Holidays count as weekends." as context
    And I start over
    Then the agent read the code 3 times

  # AC34 (ADR-gzq6): a refinement can be discarded until an approval writes to the tracker.
  Scenario: A ticket's refinement is discarded and can be started afresh
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I discard the refinement
    Then ACME-101 has no refinement
    And Jira has no new comment on ACME-101
    And the audit log records discarding "ACME-101" by "demo.developer"
    When I start refining ACME-101
    Then the agent asks what the ticket changes and proposes an answer

  Scenario: An approved refinement cannot be discarded
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    Then discarding the refinement is refused because "An approved refinement is read-only"

  # AC36 (ADR-r836): an approved spec becomes a draft again, to chat about it once more.
  Scenario: An approval is withdrawn to chat about the spec again
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    And I withdraw the approval of the spec
    Then the spec is a draft again and Jira has no new comment on ACME-101
    When I send the draft back because "A rule for holidays is missing"
    Then the chat is back at the rules with the idea, the why and the decisions kept
    When I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    Then Jira has a new comment on ACME-101 that replaces the spec approved earlier
    And the audit log records withdrawing the approval of "ACME-101" by "demo.developer"

  Scenario: An approval is not withdrawn while the plan is approved
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    And the plan of ACME-101 is written and approved
    Then withdrawing the approval of the spec is refused because "withdraw the plan's approval first"

  # AC36 (ADR-p72h): a withdrawn spec's plan is not approved, so its approval writes nothing to the tracker.
  Scenario: The plan of a withdrawn spec is not approved
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I accept every proposal until the draft is ready
    And I check the draft against today's code
    And I approve the draft
    And the plan of ACME-101 is written
    And I withdraw the approval of the spec
    Then approving the plan of ACME-101 is refused because "approve the spec again first"
    And Jira has 0 sub-tasks under ACME-101
