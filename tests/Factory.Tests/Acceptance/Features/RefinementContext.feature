@REQ-037
Feature: Context for the refinement chat, and new features
  The developer gives the refinement agent extra context: files, other Jira
  issues and GitHub issues. A new feature is refined without a ticket, starts
  with the developer's first message in the chat, is named from its idea, and
  is created in Jira when its spec is approved.

  Scenario: A Jira issue added as context reaches the agent and the spec
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I add the Jira issue ACME-103 as context
    Then the refinement has the context "Jira ACME-103"
    And the agent asks the current step again and names ACME-103
    When I accept every proposal until the draft is ready
    Then the spec lists "Jira ACME-103" under Context

  Scenario: A file and a GitHub issue are added and removed
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I add the file "notes.md" with "Limits come from the installer's manual." as context
    And I add the GitHub issue "acme/thermostat-app#12" as context
    Then the refinement has the context "File notes.md"
    And the refinement has the context "GitHub acme/thermostat-app#12"
    When I remove the context "File notes.md"
    Then the refinement has 1 item of context
    And the audit log records adding and removing context by "demo.developer"

  Scenario: Context that cannot be read is refused
    Given the factory runs in demo mode
    When I start refining ACME-101
    Then adding the Jira issue ACME-999 as context is refused because "does not exist"
    And adding the Jira issue ACME-101 as context is refused because "being refined"
    And adding a binary file as context is refused because "text"

  Scenario: The text of a PDF and a Word document becomes context
    Given the factory runs in demo mode
    When I start refining ACME-102
    And I add a PDF "limits.pdf" saying "Targets stay between 5 and 30 degrees" as context
    And I add a Word document "installer.docx" saying "Show the reason for a refused target" as context
    Then the refinement has the context "File limits.pdf"
    And the refinement has the context "File installer.docx"
    And the agent's prompt carries "Targets stay between 5 and 30 degrees" and "Show the reason for a refused target"

  Scenario: A document the factory cannot read is refused
    Given the factory runs in demo mode
    When I start refining ACME-101
    Then adding the document "old.doc" is refused because "old Word format"
    And adding the document "scan.pdf" without text is refused because "no text"
    And adding the document "broken.docx" with broken content is refused because "cannot be read"

  Scenario: Starting over keeps the context
    Given the factory runs in demo mode
    When I start refining ACME-101
    And I add the Jira issue ACME-103 as context
    And I start over
    Then the refinement has the context "Jira ACME-103"

  Scenario: A new feature is refined from scratch and created in Jira on approval
    Given the factory runs in demo mode
    When I start a new feature with "Frost protection"
    Then the new feature waits in Needs you
    When I accept every proposal until the draft is ready
    And I approve the draft
    Then Jira has a new Story "Frost protection" with the idea and why
    And the new Story has the spec comment and no sub-task
    And the new Story is synced as a ticket with an approved refinement
    And the hidden scenarios are named after the new Story
    And the audit log records creating the Jira issue by "demo.developer"

  # REQ-002 AC34 (ADR-gzq6): a new feature given up leaves the Refine page and Needs you.
  @REQ-002
  Scenario: A new feature that was given up is discarded
    Given the factory runs in demo mode
    When I start a new feature with "Frost protection"
    Then the new feature waits in Needs you
    When I discard the refinement
    Then the new feature is no longer listed or waiting in Needs you
    And the audit log records discarding "new feature" by "demo.developer"

  # AC12: issues named in the chat or in a new feature's first message join the context by themselves.
  Scenario: Issues named in the chat are added to the context
    Given the factory runs in demo mode
    When I start a new feature with "Lock the buttons. Works like ACME-102."
    Then the refinement has the context "Jira ACME-102"
    And the agent's first turn says it added Jira ACME-102
    When I answer "Lock the buttons, as in ACME-104 and not UTF-8"
    Then the refinement has the context "Jira ACME-104"
    And the refinement has 2 items of context
    And the audit log records adding 2 named issues by "demo.developer"

  # AC1 (ADR-0074): files attached in the answer box go with the answer, before the issues it names.
  Scenario: Files sent with an answer join the context before the agent's next turn
    Given the factory runs in demo mode
    When I start a new feature with "Lock the buttons."
    And I answer "Lock them as the notes say, like ACME-104" with the file "notes.md" saying "Lock after 30 seconds."
    Then the refinement has the context "File notes.md"
    And the refinement has the context "Jira ACME-104"
    And the agent's last turn says "I added File notes.md, Jira ACME-104 to the context."
    And the audit log records adding the file "notes.md" with an answer by "demo.developer"

  Scenario: An answer with a file that cannot be read is refused whole
    Given the factory runs in demo mode
    When I start a new feature with "Lock the buttons, like ACME-102."
    Then answering "Lock them, as in ACME-104" with a binary file is refused because "not a text file"
    And the refinement has 1 item of context
    And the conversation has 2 turns

  Scenario: An issue named in a draft joins the context
    Given the factory runs in demo mode
    When I start a new feature with "Keep pipes from freezing."
    And I accept every proposal until the draft is ready
    And I name "see ACME-103" in the context
    Then the refinement has the context "Jira ACME-103"

  # AC7, AC14 (ADR-0058): no start form; the feature is named from its idea once the idea is accepted.
  Scenario: A new feature starts with the first message and is named from its idea
    Given the factory runs in demo mode
    When I start a new feature with "Keep pipes from freezing while the residents are away. They travel a lot."
    Then the new feature has no name yet
    When I answer "Keep pipes from freezing while away."
    Then the new feature is named "Keep pipes from freezing while away"
    When I accept every proposal until the draft is ready
    And I rename the new feature to "Frost guard" in the draft
    And I approve the draft
    Then Jira has a new Story "Frost guard" with the idea and why
    And the new Story has the spec comment and no sub-task
