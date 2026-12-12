@REQ-jby9
Feature: Fitting a customised Jira Data Center project
  Jira DC projects are rarely stock: issue types are translated, fields are
  required, epics need a name and every team has its own workflow. The team
  says how its project is set up; the health page says whether it fits
  before anyone approves a spec.

  Scenario: Sub-tasks are recognised by Jira's flag, not by their name
    Given Jira lists ACME-101 as a Story and ACME-105 as a "Sub-Task" of a sub-task type, as a German Jira does
    When the factory reads the issues of project ACME from Jira
    Then only ACME-105 is read as a sub-task

  Scenario: The sync reads only the issues the team's condition selects
    Given the Jira sync condition is "statusCategory != Done"
    When the factory reads the issues of project ACME from Jira
    Then Jira is searched with project = "ACME" AND (statusCategory != Done) ORDER BY key ASC

  Scenario: A new feature's issue carries the fields the project requires
    Given the Jira feature fields set components to [{"name":"Backend"}]
    When the factory creates the new feature "Frost protection" in Jira
    Then Jira receives the new issue with components [{"name":"Backend"}]

  Scenario: A new feature refined with an epic in its context joins that epic
    Given the Epic Link field is customfield_10101 and ACME-90 is an epic
    When the factory creates the new feature "Frost protection" in Jira with ACME-90 in its context
    Then Jira receives the new issue with customfield_10101 "ACME-90"

  Scenario: A ticket moves by the transition that leads to the configured status
    Given runs move tickets to "In Progress" and ACME-101 can go there by transition 11
    When the factory moves ACME-101 because a run started
    Then Jira performs transition 11 on ACME-101

  Scenario: The health check names a required field nothing fills
    Given project ACME requires Component/s on a Story and the factory gives it no value
    When the health page checks the Jira project ACME
    Then the check fails naming "required field 'Component/s' (components)" and "Factory:Jira:FeatureFields:components"

  Scenario: A new feature is created as the issue type chosen in its draft
    Given a new feature "Frost protection" drafted in demo mode
    When the developer chooses Bug as its issue type and approves it
    Then its Jira issue is a Bug
