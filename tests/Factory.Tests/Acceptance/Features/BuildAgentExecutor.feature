Feature: Agent runs on a build agent
  The build-agent executor queues the AI build on TeamCity or GitHub Actions
  with a one-time bundle link and, on TeamCity, the Copilot token as its only
  password parameter, waits for it, and reads
  the result from the artifacts. In demo mode a simulated agent runs the build.

  Background:
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved

  @REQ-014
  Scenario: A run on a build agent becomes a pull request like any other
    When I plan ACME-101 with implement-ticket v2 on build-agent to start now
    And the scheduler ticks
    Then the run succeeded with 3 of 3 hidden scenarios passed
    And Bitbucket has a pull request "ACME-101: Night mode lowers the target temperature (run 1)" from factory/ACME-101-1

  @REQ-014
  Scenario: The build gets a bundle link and only the Copilot token
    When I plan ACME-101 with implement-ticket v2 on build-agent to start now
    And the scheduler ticks
    Then TeamCity queued SoftwareFactory_AiRun with a bundle link and the run id
    And the Copilot token was its only password parameter
    And the audit log records the TeamCity build by "factory"
    And no bundle link is left open

  @REQ-014
  Scenario: A bundle link works once
    Given a bundle link for run 7
    When a build agent downloads it
    Then it gets the bundle zip of run 7
    When a build agent downloads it again
    Then the download is refused
    And the audit log records the download and the refusal

  @REQ-014
  Scenario: An expired bundle link is refused
    Given a bundle link for run 7
    And 16 minutes pass
    When a build agent downloads it
    Then the download is refused
