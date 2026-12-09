@REQ-030
Feature: Live updates
  Open pages show what changed in the factory without a reload: the backend
  announces every saved area on an event stream, and the UI reads it again.

  Scenario: The event stream opens with a ready event
    Given the factory runs in demo mode
    When the client follows /api/events
    Then the event stream sends "ready"

  Scenario: A write through the API is announced
    Given the factory runs in demo mode
    And the client follows /api/events
    When the client starts refining ACME-101 through the API
    Then the event stream announces "refinements" and "audit"

  Scenario: A run of the night runner is announced
    Given the factory runs in demo mode
    And ACME-101 is refined and approved
    When I plan ACME-101 with implement-ticket v2 to start now
    And the client follows /api/events
    And the scheduler ticks
    Then the event stream announces "runs" and "reviews"

  Scenario: Another machine cannot follow the stream
    Given the factory runs in demo mode
    When another machine reads /api/events
    Then the response status is 401
