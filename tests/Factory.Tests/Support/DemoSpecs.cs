using Factory.Connectors.Fakes;
using Factory.Core.Bundles;
using Factory.Core.Domain;

namespace Factory.Tests.Support;

/// <summary>An approved refinement of demo ticket ACME-101, as milestone 5 will produce it.</summary>
public static class DemoSpecs
{
  public const string Acme101Spec = """
    # Spec: ACME-101 — Night mode lowers the target temperature

    ## Why

    Residents save energy at night without changing the thermostat by hand.

    ## Rules

    ### Rule 1: The target is lowered at night

    - Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C.

    ### Rule 2: The set target applies by day

    - Given a target of 20 °C, when it is 12:00, then the effective target is 20 °C.
    """;

  public const string Acme101HiddenNight = """
    @ACME-101
    Feature: Night mode — the target is lowered at night

     Scenario: Just after the night starts
      Given a thermostat with a target of 21 °C
      When the time is 22:00
      Then the effective target is 18 °C

     Scenario: Just before the night ends
      Given a thermostat with a target of 21 °C
      When the time is 05:59
      Then the effective target is 18 °C
    """;

  public const string Acme101HiddenDay = """
    @ACME-101
    Feature: Night mode — the set target applies by day

     Scenario: The morning starts
      Given a thermostat with a target of 21 °C
      When the time is 06:00
      Then the effective target is 21 °C
    """;

  public static IReadOnlyList<string> Acme101HiddenScenarios { get; } = [Acme101HiddenNight, Acme101HiddenDay];

  public static IReadOnlyList<string> Acme101ImpactFiles { get; } =
    ["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"];

  public static Ticket TicketOf(string key)
  {
    var issue = DemoData.Issues.Single(i => i.Key == key);
    return new Ticket
    {
      Key = issue.Key,
      Summary = issue.Summary,
      Description = issue.Description,
      AcceptanceCriteria = issue.AcceptanceCriteria.ToList(),
      Status = issue.Status,
    };
  }

  public static BundleRequest Acme101Request(int runId, string? promptVersion = "v2", string spec = Acme101Spec) =>
    new(runId, TicketOf("ACME-101"), spec, Acme101ImpactFiles, "implement-ticket", promptVersion);
}
