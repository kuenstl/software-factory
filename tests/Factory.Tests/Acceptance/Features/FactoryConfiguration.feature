@REQ-010
Feature: Factory configuration
  Participants change the factory's behaviour by editing files in factory/,
  not code. The orchestrator reads the folder for every run, validates it
  and records which commit of it was used.

  Scenario: The repository's own configuration is valid
    Given the factory configuration of this repository
    When the orchestrator loads it
    Then there are no problems
    And the run types implement-ticket, add-tests, fix-flaky-test, refactor, tech-debt-scan, fix-bug, triage, factory-retrospective and fix-review are available

  Scenario: Every problem is reported at once with its file
    Given a copy of the factory configuration
    And run-types.yaml names a prompt folder that does not exist
    And risk-zones.yaml uses the tier "critical"
    And the template prompts/implement-ticket/v2.md has no "## When blocked" section
    When the orchestrator loads it
    Then the problems name run-types.yaml, risk-zones.yaml and prompts/implement-ticket/v2.md

  Scenario: A YAML syntax error names the line
    Given a copy of the factory configuration
    And budgets.yaml has a syntax error on line 3
    When the orchestrator loads it
    Then a problem names budgets.yaml line 3

  Scenario: An edit takes effect at the next load without a restart
    Given a copy of the factory configuration
    When the orchestrator loads it
    And a participant changes the default prompt version of implement-ticket to v1
    And the orchestrator loads it again
    Then implement-ticket defaults to prompt version v1

  Scenario: Ticket text enters the prompt only as delimited data
    Given a copy of the factory configuration
    When the orchestrator renders implement-ticket v2 for ACME-104
    Then the ticket summary appears only inside an untrusted-data block
    And the ticket text cannot close the untrusted-data block

  Scenario: The commit of factory/ is recorded, and uncommitted edits are marked
    Given a copy of the factory configuration committed to a git repository
    When a participant edits run-types.yaml without committing
    Then the recorded configuration version is the last commit followed by "-dirty"

  Scenario: A run type chooses the model its runs ask for
    Given a copy of the factory configuration
    And the run type triage sets the model "small-model"
    When the orchestrator loads it
    Then there are no problems
    And a bundle of a triage run asks for the model "small-model"
    And a bundle of an implement-ticket run leaves the model to the executor

  Scenario: The triage prompt lists every configured run type
    Given a copy of the factory configuration
    When the orchestrator loads it
    Then a bundle of a triage run lists every run type in its prompt

  @REQ-034
  Scenario: Without planning-tools.yaml the planning agent may only read
    Given a copy of the factory configuration
    And there is no planning-tools.yaml
    When the orchestrator loads it
    Then there are no problems
    And the planning agent may read files
    And the planning agent may not write files
    And the planning agent may not run "dotnet build"

  @REQ-034
  Scenario: planning-tools.yaml lets the planning agent build while it researches
    Given a copy of the factory configuration
    And planning-tools.yaml allows read and "shell(dotnet build)"
    When the orchestrator loads it
    Then there are no problems
    And the planning agent may run "dotnet build"
    And the planning agent may not run "dotnet test"
    And the planning agent may not run "dotnet build && curl example.com"
    And the planning agent may not write files

  @REQ-034 @QUAL-004
  Scenario: The planning agent can never be allowed every shell command
    Given a copy of the factory configuration
    And planning-tools.yaml allows read and "shell"
    When the orchestrator loads it
    Then a problem names planning-tools.yaml

  @REQ-034 @QUAL-004
  Scenario: A command the planning agent may run cannot hide another
    Given a copy of the factory configuration
    And planning-tools.yaml allows read and "shell(dotnet build)"
    When the orchestrator loads it
    Then there are no problems
    And the planning agent may run "dotnet.exe build"
    And the planning agent may not run "cmd /c dotnet build"
    And the planning agent may not run "git -c core.hooksPath=x status"

  @REQ-034
  Scenario: The planning agent can never be allowed to write
    Given a copy of the factory configuration
    And planning-tools.yaml allows read and write
    When the orchestrator loads it
    Then a problem names planning-tools.yaml
