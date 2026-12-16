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

  Scenario: The check without the agents names the tokens and whether each is stored
    Given a desktop backend's data folder where nothing is set up
    And the Copilot CLI and a signed-in Claude CLI are installed
    When the wizard saves these settings:
      | setting        | value         |
      | sourceControl  | GitHub        |
      | issueTracker   | Jira          |
      | buildServer    | TeamCity      |
      | executor       | copilot-sdk   |
    And the wizard stores the token "jira-token" as "jira-value"
    And the setup is checked without the agents
    Then the check asks for the tokens "jira-token, github-token, teamcity-token, copilot-token"
    And the check shows only the token "jira-token" as stored
    And no agent tool was started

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

  @REQ-001
  Scenario: Real mode after the demo shows none of the demo's tickets
    Given a desktop backend's data folder where nothing is set up
    When the desktop backend starts in demo mode with that data folder
    Then the overview lists the ticket "ACME-101"
    When the desktop backend stops
    And the wizard saves these settings:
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
    Then the overview lists no ticket

  @REQ-001
  Scenario: Real mode moves the demo's data out of a data folder from before the demo had its own
    Given a desktop backend's data folder where nothing is set up
    When the desktop backend starts in demo mode with that data folder
    Then the overview lists the ticket "ACME-101"
    When the desktop backend stops
    And the demo's database is put where a backend from before ADR-0064 kept it
    And the wizard saves these settings:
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
    Then the overview lists no ticket
    And the audit log records "demo.data.moved"
    When the desktop backend stops
    And the wizard saves {"mode":"Demo"}
    And the desktop backend starts in demo mode with that data folder
    Then the overview lists the ticket "ACME-101"

  Scenario: The factory's window can open the wizard without the tray
    Then the app gives its factory window the function the UI's "Switch to real mode" calls

  Scenario: The factory's window draws its own title bar with minimize, maximize and close
    Then the app gives its factory window the controls the UI's title bar calls

  Scenario: One GitHub address is enough for the repository, its issues and its builds
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves these settings:
      | setting       | value                                         |
      | repositoryUrl | https://github.com/kuenstl/software-factory   |
      | executor      | copilot-sdk                                   |
    And the setup is checked
    Then the saved settings hold the GitHub repository "kuenstl/software-factory" and use GitHub Issues and GitHub Actions
    And the check asks for the tokens "github-token, copilot-token"
    And the check shows the repository address "https://github.com/kuenstl/software-factory"

  Scenario: A Bitbucket clone address names the server, the project and the repository
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves these settings:
      | setting       | value                                                      |
      | repositoryUrl | https://bitbucket.example.test/scm/SHOP/webshop.git        |
    And the setup is checked
    Then the check names these as missing:
      | item          | missing                                                   |
      | issueTracker  | Jira base URL (https://…), Jira project key               |
      | sourceControl |                                                           |
      | buildServer   | TeamCity base URL (https://…)                             |
      | executor      | Copilot or Claude as the agent                            |
      | tokens        | token jira-token, token bitbucket-token, token teamcity-token |
    And the check shows the repository address "https://bitbucket.example.test/projects/SHOP/repos/webshop"

  Scenario Outline: Saving refuses a repository address that is none
    Given a desktop backend's data folder where nothing is set up
    When the wizard saves <settings>
    Then saving fails naming "<named>"
    And there is no settings file

    Examples:
      | settings                                                | named                           |
      | {"repositoryUrl":"http://github.com/kuenstl/factory"}   | repositoryUrl must be the https |
      | {"repositoryUrl":"https://bitbucket.org/team/shop"}     | Bitbucket Cloud                 |
      | {"issueRepositoryUrl":"https://bitbucket.example.test/scm/SHOP/webshop.git"} | issueRepositoryUrl must be a GitHub repository |

  Scenario: The agents on this machine are used with the logins they hold
    Given a desktop backend's data folder where nothing is set up
    And the Copilot CLI and a signed-in Claude CLI are installed
    When the wizard saves these settings:
      | setting       | value                                         |
      | repositoryUrl | https://github.com/kuenstl/software-factory   |
      | executor      | claude                                        |
      | claudeRuntime | Cli                                           |
    And the wizard stores the token "github-token" as "github-value"
    And the setup is checked
    Then the check lists the agents "copilot-sdk, claude" as installed
    And the check asks for the tokens "github-token"
    And real mode is ready

  Scenario: The agent tools are asked side by side, each one question at a time
    Given a desktop backend's data folder where nothing is set up
    And the Copilot CLI and a signed-in Claude CLI are installed
    When the setup is checked
    Then the check lists the agents "copilot-sdk, claude" as installed
    And no agent tool was asked two questions at once

  Scenario: A Claude CLI that is not signed in keeps real mode from starting
    Given a desktop backend's data folder where nothing is set up
    And the Claude CLI is installed but not signed in
    When the wizard saves these settings:
      | setting       | value                                         |
      | repositoryUrl | https://github.com/kuenstl/software-factory   |
      | executor      | claude                                        |
      | claudeRuntime | Cli                                           |
    And the setup is checked
    Then real mode is not ready
    And the check names these as missing:
      | item          | missing                                                   |
      | issueTracker  |                                                           |
      | sourceControl |                                                           |
      | buildServer   |                                                           |
      | executor      | a Claude CLI login (run `claude auth login`)              |
      | tokens        |                                                           |

  Scenario: Continuing from the repository does not look for the agents again
    Given a desktop backend's data folder where nothing is set up
    And the Copilot CLI and a signed-in Claude CLI are installed
    When the wizard saves these settings:
      | setting       | value                                         |
      | repositoryUrl | https://github.com/kuenstl/software-factory   |
    And the setup is checked without the agents
    Then the check shows the repository address "https://github.com/kuenstl/software-factory"
    And no agent tool was started

  Scenario: The wizard says a repository is found only when git finds it there
    Given git finds a repository at "https://github.com/kuenstl/software-factory.git"
    When the wizard looks up "https://github.com/kuenstl/software-factory"
    Then the lookup answers "found"
    When the wizard looks up "https://github.com/kuenstl/software-factor"
    Then the lookup answers "missing" naming "not found, or private"

  Scenario: A Bitbucket address is looked up at its clone address
    Given git finds a repository at "https://bitbucket.example.test/scm/shop/webshop.git"
    When the wizard looks up "https://bitbucket.example.test/projects/SHOP/repos/webshop/browse"
    Then the lookup answers "found"

  Scenario: A server that does not answer is named with git's reason
    Given git cannot reach "github.example.test"
    When the wizard looks up "https://github.example.test/team/shop"
    Then the lookup answers "unreachable" naming "Could not resolve host: github.example.test"

  Scenario: An address that is none is not looked up
    Given git finds a repository at "https://github.com/kuenstl/software-factory.git"
    When the wizard looks up "http://github.com/kuenstl/software-factory"
    Then the lookup answers "invalid" naming "must be the https://"
    And git was not asked
