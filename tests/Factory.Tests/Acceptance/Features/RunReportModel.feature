Feature: The run report names the model
  The pull request description says which model the executor asked for, so a
  reviewer knows what wrote the patch and runs on different models can be compared.

  @REQ-005 @REQ-014
  Scenario: The run report names the model the run type asks for
    Given the factory runs in demo mode where implement-ticket asks for the model "demo-model-1"
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run records the model "demo-model-1"
    And the pull request description names the model "demo-model-1"

  @REQ-005
  Scenario: The run report says the runtime chose the model when nobody named one
    Given the factory runs in demo mode
    And ACME-101 is refined and planned
    When I start ACME-101 with implement-ticket v2
    And the scheduler ticks
    Then the run records no model
    And the pull request description says the runtime chose the model
