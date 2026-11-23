Feature: Operating the factory
  Operators see whether the factory can work tonight, and who did what.

  @REQ-008
  Scenario: The health page checks every connection
    Given the factory runs in demo mode
    When I open the health page
    Then the connections Jira, Bitbucket, TeamCity, Source mirror and Copilot are OK
    And the page shows the configuration commit and the run budget

  @REQ-008
  Scenario: A token that expires soon is flagged two weeks ahead
    Given the factory runs with jira-token expiring in 10 days
    When I look at the tokens
    Then jira-token is flagged "Expires in 10 days"

  @REQ-009
  Scenario: The audit log lists the newest entries first
    Given the factory runs in demo mode
    And ACME-101 and ACME-102 are refined and approved
    When I open the audit log page
    Then the newest entry comes first
    And I see an entry "refinement.approve" by "demo.developer"
