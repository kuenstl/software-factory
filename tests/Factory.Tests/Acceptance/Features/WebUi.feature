@REQ-020
Feature: Web UI
  The Svelte UI in ui/ is the factory's only UI. The backend serves it at the root, and it
  reads everything through the API, so the desktop app and a team server can ship the same pages.

  Scenario: A deep link opens the UI
    Given the factory runs in demo mode with a built UI
    When the browser opens /implementation
    Then the response is the UI's index.html

  Scenario: A missing file of the UI is not the UI
    Given the factory runs in demo mode with a built UI
    When the browser opens /_app/missing.js
    Then the response status is 404

  Scenario: An unknown API path is not the UI
    Given the factory runs in demo mode with a built UI
    When the browser opens /api/does-not-exist
    Then the response status is 404

  Scenario: A script of the UI is served as JavaScript to a browser that accepts gzip
    Given the factory runs in demo mode with a built UI
    When the browser opens /_app/start.js accepting gzip
    Then the response is the UI's script as JavaScript

  Scenario: The UI is served from its folder, not from the backend's static web assets
    Then the backend project keeps ui out of its static web assets
    And the backend project publishes the built UI

  Scenario: The UI is built while the factory runs
    Given the factory runs in demo mode before the UI is built
    When the UI is built
    And the browser opens /_app/start.js
    Then the response status is 200

  Scenario: The UI is the only UI
    Then the backend has no pages of its own
    And ui/src/routes has the pages /, /refinement, /runs, /implementation, /review, /metrics, /health and /audit

  Scenario: Every page of the UI has an end-to-end test
    Then every page under ui/src/routes is opened by a spec under ui/e2e

  Scenario: Every page below a list page leads back to it
    Then every page under ui/src/routes below a list page shows a breadcrumb to it

  Scenario: The user chooses the theme
    Then the sidebar of the UI has a theme button that goes through System, Light and Dark
    And the UI applies the saved theme before its first paint

  Scenario: The UI shows untrusted text as text only
    Then no file under ui/src renders HTML from data
