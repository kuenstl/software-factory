@REQ-018
Feature: Server hosting
  A team runs one factory as a Windows Service on a server. People sign in with Windows;
  only the members of the team's AD group get in, and the audit log names who did what.

  @REQ-008
  Scenario: An anonymous request is asked to sign in
    Given the factory runs as a team server for "CORP\Factory-Users"
    When an anonymous client reads /api/me
    Then the response status is 401

  @REQ-008
  Scenario: Someone outside the group is refused
    Given the factory runs as a team server for "CORP\Factory-Users"
    And "CORP\mallory" in "CORP\Staff" is signed in with Windows
    When the client reads /api/me
    Then the response status is 403

  @REQ-009
  Scenario: A member works and the audit log names them
    Given the factory runs as a team server for "CORP\Factory-Users"
    And "CORP\alice" in "CORP\Factory-Users" is signed in with Windows
    When the client starts refining ACME-101 through the API
    And the client accepts every proposal through the API until the draft is ready
    And the client checks the draft against today's code through the API
    And the client approves the draft through the API
    Then the refinement of ACME-101 is "Approved" by "CORP\alice"
    And every audit entry of ACME-101 names "CORP\alice"

  Scenario: A member's write without the request header is refused
    Given the factory runs as a team server for "CORP\Factory-Users"
    And "CORP\alice" in "CORP\Factory-Users" is signed in with Windows
    When the client starts refining ACME-101 without the request header
    Then the response status is 400

  Scenario Outline: A server start without what it needs stops
    Given a team server is configured without <setting>
    When the team server starts
    Then the server start stops naming "<setting>"

    Examples:
      | setting                                  |
      | Factory:Server:AllowedGroup              |
      | Factory:Server:CertificateThumbprint     |
      | Factory:Server:KeyProtectionDescriptor   |
