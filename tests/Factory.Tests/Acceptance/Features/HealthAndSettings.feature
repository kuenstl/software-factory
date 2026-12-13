@REQ-008
Feature: Health and settings
  The health page tells the operator during the day whether the factory can work tonight:
  whether it reaches every system it is wired to, when its tokens expire, and which
  configuration and budgets it runs with.

  Scenario: Demo mode reaches every fake system
    Given the factory runs in demo mode
    When the connectivity checks run
    Then every check reaches its system: Jira, Bitbucket, TeamCity, Agent

  Scenario: A check that fails says why and does not stop the others
    Given the factory starts in real mode as a desktop backend
    When the connectivity checks run
    Then the "Jira" check fails because "Secret 'jira-token' is not configured"
    And the "Bitbucket" check fails because "Secret 'bitbucket-token' is not configured"
    And there is a "Copilot" check
    And there is no "TeamCity" check

  Scenario: Without the build agent the GitHub Actions workflow is not checked
    The check asks for the workflow the build-agent executor starts; with the executor off nothing starts it.
    Given real mode is configured with Factory:BuildServer set to "GitHubActions"
    And the factory starts in real mode as a desktop backend
    When the connectivity checks run
    Then there is no "GitHub Actions" check

  @REQ-016
  Scenario: A token that expires within 14 days is a warning on the health page and in Needs you
    Given today is 2027-02-15
    And real mode has "teamcity-token" stored, expiring on 2027-02-25
    When the factory starts
    Then the health page shows "teamcity-token" as ExpiresSoon with 10 days left
    And Needs you lists "Renew token" for "teamcity-token" before every stage

  Scenario: A token with more than 14 days left is valid
    Given today is 2027-02-15
    And real mode has "teamcity-token" stored, expiring on 2027-03-15
    When the factory starts
    Then the health page shows "teamcity-token" as Valid with 28 days left
    And Needs you lists no "Renew token"

  Scenario: A required token that is not stored is named, never shown
    Given the factory starts in real mode as a desktop backend
    Then the health page shows "jira-token" as Missing
    And the health page shows no token value

  Scenario: An optional token that is not stored is not listed
    Given the factory starts in real mode as a desktop backend
    Then the health page does not list "copilot-token"

  Scenario: A token is replaced from the health page and audited without its value
    Given today is 2027-02-15
    And real mode has "teamcity-token" stored, expiring on 2027-02-25
    When the factory starts
    And I replace "teamcity-token" on the health page, valid until 2027-08-31
    Then the health page shows "teamcity-token" as Valid with 197 days left
    And the protected store holds the new "teamcity-token"
    And the audit log records "token.replace" of "teamcity-token" until 2027-08-31, without the value

  Scenario: Only a token the health page lists can be replaced
    Given the factory starts in real mode as a desktop backend
    When I replace "some-other-token" on the health page, valid until 2027-08-31
    Then the token is refused with status 404

  Scenario: Demo mode stores no tokens
    Given the factory runs in demo mode
    When I replace "jira-token" on the health page, valid until 2027-08-31
    Then the token is refused with status 409

  Scenario: The health page shows the configuration commit and the budgets
    Given the factory runs in demo mode
    When I open the health page
    Then it names the commit of factory/
    And the "default" run budget is 200 AI credits, 400000 tokens and 40 minutes
    And every run type has a run budget
