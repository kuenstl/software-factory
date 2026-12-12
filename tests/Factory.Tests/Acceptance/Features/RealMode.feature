@REQ-031
Feature: Real mode
  With Factory:Mode=Production the factory works on the team's real Jira, Bitbucket and
  TeamCity. It refuses a setup that would half work or hand the real systems to anyone
  on this machine.

  Scenario: Real mode talks to the real systems through the Copilot agent
    Given the factory starts in real mode as a desktop backend
    Then the health page names the real Jira, Bitbucket and TeamCity clients
    And the only executor is "copilot-sdk"

  @REQ-014
  Scenario: Real mode runs on Claude alone
    Given real mode is configured with Factory:Executors:CopilotSdk:Enabled set to "false"
    And real mode is configured with Factory:Executors:Claude:Enabled set to "true"
    When the factory starts
    Then the factory is running
    And the only executor is "claude"

  Scenario: A Jira token that is not stored yet does not stop the start
    Given the factory starts in real mode as a desktop backend
    Then the health page says the tickets could not be synced because "jira-token" is not configured

  Scenario: A Jira that does not answer does not keep the backend from starting
    Given real mode waits at most 0.05 seconds for the ticket sync at start
    And Jira does not answer
    When the factory starts
    Then the factory is running
    And the health page says the tickets could not be synced because "Jira did not answer within 0.05 s"

  Scenario: An issue created while the factory runs becomes a ticket without a restart
    Given the factory runs in real mode against a tracker that answers
    When the issue "Show the humidity" is created in the tracker
    And the ticket sync comes round
    Then "Show the humidity" is a ticket

  Scenario: A sync that finds nothing new writes nothing
    Given the factory runs in real mode against a tracker that answers
    When the ticket sync comes round
    Then the audit log has 1 ticket sync

  Scenario Outline: Real mode refuses an unsafe or incomplete setup
    Given real mode is configured with <setting> set to "<value>"
    When the factory starts
    Then the start stops naming "<named>"

    Examples:
      | setting                               | value       | named                                    |
      | Factory:Hosting                       | Laptop      | Factory:Hosting=Laptop                   |
      | Factory:Secrets                       | Environment | Factory:Secrets=Environment              |
      | Factory:Executors:CopilotSdk:Enabled  | false       | Factory:Executors:CopilotSdk:Enabled     |
      | Factory:Executors:BuildAgent:Enabled  | true        | Factory:Executors:BuildAgent:Enabled     |

  Scenario: A start that stops names every problem at once
    Given real mode is configured with Factory:Hosting set to "Laptop"
    And real mode is configured with Factory:Secrets set to "Environment"
    When the factory starts
    Then the start stops naming "Factory:Hosting=Laptop"
    And the start stops naming "Factory:Secrets=Environment"
