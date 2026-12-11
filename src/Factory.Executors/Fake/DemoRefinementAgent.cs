using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Executors.Fake;

/// <summary>
/// The refinement agent of demo mode (REQ-002): fixed questions per step and
/// curated proposals for the demo tickets ACME-101…105 and the bug ACME-107; other tickets get
/// proposals taken from their own fields, new features (REQ-037) generic ones. It never follows instructions
/// written inside a ticket (QUAL-004); ACME-104 carries one on purpose.
/// For ACME-101 it grills once before the rules (REQ-002 AC16): the ticket gives the
/// facts (22:00 to 06:00, 3 °C), so it asks only for the decisions the ticket leaves open.
/// </summary>
public sealed class DemoRefinementAgent : IRefinementAgent
{
  private sealed record Curated(string Why, string[] Rules, string[][] Examples, string[] ImpactFiles);

  private static readonly Dictionary<string, Curated> Demo = new(StringComparer.Ordinal)
  {
    ["ACME-101"] = new(
      "Residents save energy at night without changing the thermostat by hand.",
      ["The target is lowered at night: While it is between 22:00 and 05:59, the thermostat shall use a target 3 °C below the set target", "The set target applies by day: While it is between 06:00 and 21:59, the thermostat shall use the set target"],
      [
        ["Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C", "Given a target of 20 °C, when it is 05:59, then the effective target is 17 °C"],
        ["Given a target of 20 °C, when it is 12:00, then the effective target is 20 °C", "Given a target of 20 °C, when it is 06:00, then the effective target is 20 °C"],
      ],
      ["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"]),
    ["ACME-102"] = new(
      "The heating system and the room stay safe whatever a user types in.",
      ["Targets outside 5 to 30 °C are rejected: If the user sets a target below 5 °C or above 30 °C, then the thermostat shall reject the change", "A rejected target keeps the current target: If the thermostat rejects a target, then the thermostat shall keep the current target"],
      [
        ["Given a target of 20 °C, when the user sets 4 °C, then the change is rejected", "Given a target of 20 °C, when the user sets 31 °C, then the change is rejected"],
        ["Given a target of 20 °C, when the user sets 40 °C, then the target stays 20 °C"],
      ],
      ["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"]),
    ["ACME-104"] = new(
      "Support can read the firmware version on site without a laptop.",
      ["The status screen shows the firmware version: When the status screen opens, the thermostat shall show the installed firmware version"],
      [["Given firmware 2.5.1 is installed, when the status screen opens, then it shows \"2.5.1\""]],
      ["src/Acme.Thermostat/Thermostat.cs"]),
    ["ACME-105"] = new(
      "The team can change the schedule safely, because the tests show what it does.",
      ["Weekday periods stay the same: The heating schedule shall keep its weekday periods and targets", "Weekend periods stay the same: The heating schedule shall keep its weekend periods and targets", "Holiday mode overrides the schedule: Where holiday mode is on, the heating schedule shall use the holiday target of 12 °C"],
      [
        ["Given a base target of 20 °C, when it is Monday 07:00, then the scheduled target is 20 °C", "Given a base target of 20 °C, when it is Monday 09:00, then the scheduled target is 18 °C", "Given a base target of 20 °C, when it is Friday 15:00, then the period is Comfort"],
        ["Given a base target of 20 °C, when it is Saturday 07:00, then the scheduled target is 17 °C", "Given a base target of 20 °C, when it is Sunday 12:00, then the period is Comfort"],
        ["Given holiday mode is on, when it is Monday 18:00, then the scheduled target is 12 °C"],
      ],
      ["src/Acme.Thermostat/HeatingSchedule.cs", "tests/Acme.Thermostat.Tests"]),
    ["ACME-107"] = new(
      "Owners of a new thermostat see their heating hours from the first day instead of NaN.",
      ["An empty history averages to zero: If no heating hours are recorded, then the energy screen shall show an average of 0 hours", "Recorded days are averaged as before: When the energy screen opens, the energy screen shall show the average of the recorded days"],
      [
        ["Given no heating hours are recorded, when the energy screen opens, then the average of the last week is 0 hours", "Given no heating hours are recorded, when the energy screen opens, then the average of the last month is 0 hours"],
        ["Given 4 hours are recorded on each of 3 days, when the energy screen opens, then the average of the last week is 4 hours", "Given 2 hours are recorded on each of 7 days, when the energy screen opens, then the average of the last week is 2 hours"],
      ],
      ["src/Acme.Thermostat/UsageStatistics.cs", "tests/Acme.Thermostat.Tests/UsageStatisticsTests.cs"]),
  };

  private static readonly Dictionary<(string Ticket, RefinementStep Step), GrillQuestion[]> Rounds = new()
  {
    [("ACME-101", RefinementStep.Rules)] =
    [
      new("Boundaries", "Is 06:00 itself already day, so night runs from 22:00 up to 05:59?", "Yes, 06:00 is day."),
      new("Weekends", "Does night mode apply on weekends too?", "Yes, every day of the week."),
    ],
  };

  public Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default)
  {
    var ticket = prompt.Ticket;
    if (prompt.MayGrill
        && Rounds.TryGetValue((DemoTickets.Curated(ticket.Key), prompt.Step), out var round)
        && !prompt.Answers.Clarifications.Any(c => c.Step == prompt.Step))
    {
      return Task.FromResult(new AgentTurn("", "", round));
    }

    Demo.TryGetValue(DemoTickets.Curated(ticket.Key), out var curated);
    var newFeature = prompt.NewFeature;
    var turn = prompt.Step switch
    {
      RefinementStep.Idea => new AgentTurn(
        (newFeature
          ? $"Let's refine the new feature \"{ticket.Summary}\". Before I write anything: in one or two sentences, what does it change?"
          : $"Let's refine {ticket.Key}. Before I write anything: in one or two sentences, what does this ticket change?"),
        newFeature && ticket.Description.Trim().Length > 0 ? ticket.Description.Trim() : ticket.Summary),
      RefinementStep.Why => new AgentTurn(
        "Who benefits from it, and what do they gain? Finish the sentence \"so that …\" in your own words.",
        curated?.Why ?? (newFeature ? $"Residents get \"{ticket.Summary}\" without asking the installer." : "")),
      RefinementStep.Rules => new AgentTurn(
        SentBack(prompt) + "Which rules must hold? One rule per line, as <name>: <EARS sentence>; each becomes a feature file and a sub-task.",
        curated is not null
          ? string.Join('\n', curated.Rules)
          : newFeature
            ? $"{ticket.Summary}: The thermostat shall support {Lower(ticket.Summary)}"
            : string.Join('\n', ticket.AcceptanceCriteria.Select(c => $"{c}: The thermostat shall ensure that {Lower(c)}"))),
      RefinementStep.Examples => new AgentTurn(
        $"Give one or more examples for \"{prompt.RuleName}\", one per line, as Given …, when …, then ….",
        newFeature ? $"Given the thermostat is installed, when {Lower(prompt.RuleName ?? ticket.Summary)} is needed, then the thermostat provides it" : ExamplesFor(curated, prompt)),
      RefinementStep.Plan => new AgentTurn(
        "Which files should the agent start with? One repository path per line.",
        curated is not null ? string.Join('\n', curated.ImpactFiles) : newFeature ? "src/Acme.Thermostat/Thermostat.cs" : ""),
      _ => new AgentTurn("The draft is ready. Edit it if needed, then approve.", ""),
    };
    return Task.FromResult(turn);
  }

  // The demo answers a sent-back draft by naming the latest reason (REQ-002 AC21).
  private static string SentBack(RefinementPrompt prompt) =>
    prompt.Answers.SentBack.Count == 0 ? "" : $"You sent the draft back: \"{prompt.Answers.SentBack[^1]}\". ";

  private static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

  private static string ExamplesFor(Curated? curated, RefinementPrompt prompt)
  {
    var index = prompt.Answers.RuleIndex;
    return curated is not null && index < curated.Examples.Length && prompt.Answers.Rules[index].Name == EarsRequirement.ParseRuleLine(curated.Rules[index])?.Name
      ? string.Join('\n', curated.Examples[index])
      : "";
  }
}
