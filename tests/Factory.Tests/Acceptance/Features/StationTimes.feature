@REQ-023
Feature: Time per station
  The factory shows where a ticket's time goes, from refinement to review,
  with waiting and working apart, and names the bottleneck. Nothing new is
  measured: the times come from what the factory already records.

  Background:
    Given the factory runs in demo mode
    And ACME-101 is refined and approved

  Scenario: Waiting for the night window is the bottleneck of a planned run
    Given the time is 21:30
    When I plan ACME-101 with implement-ticket v2 for tonight
    And the time is 22:05
    And the scheduler ticks
    And I open the station times page
    Then the station Planning shows a median lead time of "30 min"
    And the station Implementation shows a median lead time of "35 min"
    And the station Implementation is the bottleneck

  Scenario: Without finished runs there is nothing to measure
    When I open the station times page
    Then the station times page says there are no finished runs yet
