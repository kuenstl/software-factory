@REQ-017 @REQ-031
Feature: First-run setup
  The desktop app's first-run wizard asks for the issue tracker, source control, build
  server, agent and tokens, and lists what real mode still needs before it starts it. The
  backend executable does the work: `setup check`, `setup save` and `secrets set`.

  Scenario: On a fresh machine the check names everything real mode needs
    Given a desktop backend's data folder where nothing is set up
    When the setup is checked
    Then real mode is not ready
    And the check names these as missing:
      | item          | missing                                                  |
      | issueTracker  | Jira base URL (https://…), Jira project key              |
      | sourceControl | Bitbucket base URL (https://…), repository project key and name |
      | buildServer   | TeamCity base URL (https://…)                            |
      | executor      | Copilot or Claude as the agent                           |
      | tokens        | token jira-token, token bitbucket-token, token teamcity-token |
    And the check has created no file in the data folder

  Scenario: Saved systems and stored tokens make real mode ready
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves these settings:
      | setting          | value                          |
      | jiraBaseUrl      | https://jira.example.test      |
      | jiraProjectKey   | SHOP                           |
      | sourceControl    | Bitbucket                      |
      | bitbucketBaseUrl | https://bitbucket.example.test |
      | repositoryOwner  | SHOP                           |
      | repositoryName   | webshop                        |
      | buildServer      | TeamCity                       |
      | teamCityBaseUrl  | https://teamcity.example.test  |
      | executor         | copilot-sdk                    |
    And the wizard stores the token "jira-token" as "jira-value"
    And the wizard stores the token "bitbucket-token" as "bitbucket-value"
    And the wizard stores the token "teamcity-token" as "teamcity-value"
    And the setup is checked
    Then real mode is ready
    And the mode is still "Demo"
    And the settings file holds no token value

  Scenario: The check asks for the tokens of the chosen systems
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves these settings:
      | setting        | value         |
      | sourceControl  | GitHub        |
      | buildServer    | GitHubActions |
      | executor       | claude        |
    And the setup is checked
    Then the check asks for the tokens "jira-token, github-token, anthropic-api-key"

  Scenario Outline: Saving refuses an address that is not https and a field it does not know
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves <settings>
    Then saving fails naming "<named>"
    And there is no settings file

    Examples:
      | settings                                     | named                          |
      | {"jiraBaseUrl":"http://jira.example.test"}   | jiraBaseUrl must be an absolute https:// URL |
      | {"jiraToken":"s3cr3t"}                       | jiraToken                      |

  Scenario: A backend started after the wizard runs in real mode
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves these settings:
      | setting          | value                          |
      | mode             | Production                     |
      | jiraBaseUrl      | https://jira.example.test      |
      | jiraProjectKey   | SHOP                           |
      | bitbucketBaseUrl | https://bitbucket.example.test |
      | repositoryOwner  | SHOP                           |
      | repositoryName   | webshop                        |
      | teamCityBaseUrl  | https://teamcity.example.test  |
      | executor         | claude                         |
    And the desktop backend starts with that data folder
    Then the health page names the mode "Production" and the Jira project "SHOP"

  Scenario: The factory's window can open the wizard without the tray
    Then the app gives its factory window the function the UI's "Switch to real mode" calls
