@REQ-001
Feature: Demo mode
  Developers run the whole factory on a laptop with `dotnet run`,
  without Jira, Bitbucket, TeamCity or a Copilot login.

  Scenario: The overview lists the demo tickets synced from the fake Jira
    Given the factory runs in demo mode
    When I open the overview page
    Then I see the tickets ACME-101, ACME-102, ACME-103, ACME-104, ACME-105, ACME-106, ACME-107, ACME-108

  Scenario: A fixed dev user is signed in
    Given the factory runs in demo mode
    When I open the overview page
    Then I am signed in as "demo.developer"
    And the page shows that demo mode is active

  Scenario: Demo mode serves only this machine
    Given the factory runs in demo mode
    When another machine opens the overview page
    Then it is not signed in

  Scenario: The navigation names every workflow stage
    Given the factory runs in demo mode
    When I open the overview page
    Then the navigation has the stages I Refine, II Plan, III Morning report and IV Review

  Scenario: The ticket sync is recorded in the audit log
    Given the factory runs in demo mode
    When I open the audit log page
    Then I see an entry "tickets.sync" by "factory"

  Scenario: The FakeExecutor returns a canned patch that applies to the demo repository
    Given a context bundle for the demo ticket ACME-101
    When the FakeExecutor runs it
    Then the run succeeds
    And the patch applies cleanly to the demo repository

  Scenario: The FakeExecutor blocks on a ticket without a canned patch
    Given a context bundle for the demo ticket ACME-103
    When the FakeExecutor runs it
    Then the run is blocked with an open question
    And there is no patch
