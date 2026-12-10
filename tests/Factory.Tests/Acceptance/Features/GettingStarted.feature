@REQ-035
Feature: Getting started
  After the setup, the getting-started page checks the setup from /api/health and
  walks the first ticket through the four stages from /api/overview. The page itself
  is tested with Vitest and Playwright; these scenarios fix what the API gives it.

  Scenario: The health answer has every check of the setup
    Given the factory runs in demo mode
    When the client reads /api/health
    Then the response names the mode "Demo"
    And the response names how many tickets were synced from Jira, without an error
    And the response names a valid factory configuration with its commit
    And the response names at least one executor and the night window

  Scenario: A broken configuration is a problem of the setup
    Given the factory runs in demo mode with a broken factory configuration
    When the client reads /api/health
    Then the response names the factory configuration as not valid, with its problems

  Scenario: The first ticket comes from the overview
    Given the factory runs in demo mode
    When the client reads /api/overview
    Then the response names the four stages I to IV in workflow order
    And the first ticket to refine in the response is ACME-101 with the page refinement/ACME-101
