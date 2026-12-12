@REQ-019
Feature: Web API
  Everything the UI shows and does is available as JSON under /api, so the
  web UI, the desktop app and a team server use one backend.

  Scenario: The overview is available as JSON
    Given the factory runs in demo mode
    When the client reads /api/overview
    Then the response lists "Refine" for ACME-101, ACME-102, ACME-103, ACME-104, ACME-105, ACME-106, ACME-107 and ACME-108 in stage I
    And stage I has 8 open items

  Scenario: A ticket is refined and approved through the API
    Given the factory runs in demo mode
    When the client starts refining ACME-101 through the API
    And the client accepts every proposal through the API until the draft is ready
    And the client checks the draft against today's code through the API
    And the client approves the draft through the API
    Then the refinement of ACME-101 is "Approved" by "demo.developer"
    And Jira has 2 sub-tasks under ACME-101

  Scenario: A write without the request header is refused
    Given the factory runs in demo mode
    When the client starts refining ACME-101 without the request header
    Then the response status is 400
    And ACME-101 has no refinement

  Scenario: Another machine gets nothing
    Given the factory runs in demo mode
    When another machine reads /api/overview
    Then the response status is 401
