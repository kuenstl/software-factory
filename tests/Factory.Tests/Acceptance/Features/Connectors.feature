@REQ-015
Feature: Real connectors
  The orchestrator talks to the team's Jira Data Center, Bitbucket Data
  Center and TeamCity through the same ports as the demo fakes. The calls
  are checked against responses recorded from sandbox servers or, where
  none has run yet, built from the vendors' docs.

  Scenario: The Jira client reads every ticket of a project across result pages
    Given Jira answers the project search with two pages of recorded results
    When the factory lists the issues of project ACME
    Then it gets ACME-101, ACME-102, ACME-103 in key order

  Scenario: A review finding becomes a line comment on the added line
    Given Bitbucket accepts a comment on pull request 7
    When the factory comments "Major: night window is not tested at 06:00" on line 10 of src/Acme.Thermostat/Thermostat.cs
    Then Bitbucket receives an anchor on added line 10 of the new file

  Scenario: A review finding on an unchanged line becomes a comment on the context line
    Given Bitbucket accepts a comment on pull request 7
    When the factory comments "Minor: the guard above is not tested" on context line 13 of src/Acme.Thermostat/Thermostat.cs
    Then Bitbucket receives an anchor on context line 13 of the new file

  Scenario: A Bitbucket pull request diff reads like a git diff
    Given Bitbucket answers the diff of pull request 7 with its src:// and dst:// file names
    When the factory reads the diff of pull request 7
    Then the diff names src/Acme.Thermostat/Thermostat.cs with git's a/ and b/ prefixes
    And the lines of its hunk are as Bitbucket sent them

  Scenario: A request refused by Bitbucket's rate limit is sent again
    Given Bitbucket refuses a comment on pull request 7 with 429 and then accepts it
    When the factory comments "x" on line 1 of README.md
    Then Bitbucket received the same comment twice and the factory got the posted comment

  Scenario: A run report longer than Bitbucket takes is cut with a note
    Given Bitbucket accepts a pull request
    When the factory opens a pull request with a run report of 40000 characters
    Then Bitbucket receives a description of 32000 characters that ends with a note that it was cut

  Scenario: The orchestrator pushes a factory branch with the executor's patch
    Given a git remote holding the demo repository on main
    When the orchestrator pushes the ACME-101 patch as factory/ACME-101-1
    Then the remote has factory/ACME-101-1 one commit ahead of main

  Scenario: An existing factory branch is never overwritten
    Given a git remote holding the demo repository on main
    And the orchestrator pushed the ACME-101 patch as factory/ACME-101-1
    When the orchestrator pushes the ACME-102 patch as factory/ACME-101-1
    Then the push is refused because the branch exists
    And factory/ACME-101-1 still holds the ACME-101 patch

  Scenario: Artifacts in folders are found
    Given TeamCity build 2001 published patch.diff and reports/run-report.json
    When the factory lists the artifacts of build 2001
    Then it gets patch.diff and reports/run-report.json

  Scenario: Every REST call carries the token as bearer header and nowhere else
    Given Bitbucket accepts a comment on pull request 7
    When the factory comments "x" on line 1 of README.md
    Then the request carries the token in the Authorization header only

  Scenario: Connectors refuse a base URL that is not HTTPS
    Given the Jira base URL is configured as http://jira.example.test
    When the orchestrator wires the real connectors
    Then it refuses to start with a message naming Factory:Jira:BaseUrl
