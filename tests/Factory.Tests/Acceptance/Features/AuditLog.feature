@REQ-009
Feature: Audit log
  Every action with an effect outside the factory is accountable: who did it, what,
  on what, and when. The audit log page lists the entries, newest first, and loads
  older ones on request.

  Scenario: Starting and approving a refinement are recorded, newest first
    Given the factory runs in demo mode
    When the client starts refining ACME-101 through the API
    And the client accepts every proposal through the API until the draft is ready
    And the client checks the draft against today's code through the API
    And the client approves the draft through the API
    Then the audit log lists "refinement.approve" before "jira.comment" before "refinement.start" before "tickets.sync"
    And every audit entry names who, what, on what and when

  Scenario: The audit log is shown only to signed-in users
    Given the factory runs in demo mode
    When another machine reads /api/audit
    Then the response status is 401

  Scenario: Older entries load below the latest 200
    Given the factory runs in demo mode
    And the audit log holds 250 more entries
    Then the audit log page lists 200 entries, newest first, and offers older ones
    When I load older audit entries
    Then the audit log page lists every entry, newest first, and offers no older ones
