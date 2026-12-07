@REQ-020
Feature: Web UI
  The Svelte UI in ui/ is served under /ui/ and reads everything through the API,
  so the desktop app and a team server can ship the same pages.

  Scenario: A deep link opens the UI
    Given the factory runs in demo mode with a built UI
    When the browser opens /ui/morning-report/2026-12-07
    Then the response is the UI's index.html

  Scenario: A missing file of the UI is not the UI
    Given the factory runs in demo mode with a built UI
    When the browser opens /ui/_app/missing.js
    Then the response status is 404

  Scenario: The UI is built while the factory runs
    Given the factory runs in demo mode before the UI is built
    When the UI is built
    And the browser opens /ui/_app/start.js
    Then the response status is 200

  Scenario: The UI has every page of the Blazor UI
    Then every page of the Blazor UI has a page under ui/src/routes
    And the UI links every page of the Blazor UI inside itself

  Scenario: The UI shows untrusted text as text only
    Then no file under ui/src renders HTML from data
