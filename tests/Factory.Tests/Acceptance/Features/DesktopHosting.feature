@REQ-017
Feature: Desktop hosting
  The desktop app starts the backend on this PC for the signed-in user. Only the app,
  which reads the address and token of this start from a private file, may use it.

  Scenario: The API needs the token of this start
    Given the factory runs as a desktop backend
    When the client reads /api/me without the token
    Then the response status is 401
    When the client reads /api/me with the token of this start
    Then the response status is 200
    And the client is signed in as the user the backend runs as

  Scenario: A request for another host name is refused
    Given the factory runs as a desktop backend
    When a web page served from "attacker.example" calls the backend with the token
    Then the response status is 400

  Scenario: The address and the token are in a file only I can read
    Given the factory runs as a desktop backend on a free port
    Then backend.json names a loopback address and the token of this start
    And only the user can read backend.json

  Scenario: The app stops the backend
    Given the factory runs as a desktop backend
    When the app stops the backend with the token of this start
    Then the response status is 202
    And the backend shuts down

  Scenario: Only a desktop backend can be stopped from outside
    Given the factory runs in demo mode
    When the client stops the backend
    Then the response status is 404

  Scenario: Only one backend runs per user
    Given the factory runs as a desktop backend
    When a second desktop backend starts for the same user
    Then the second backend stops because one runs already
