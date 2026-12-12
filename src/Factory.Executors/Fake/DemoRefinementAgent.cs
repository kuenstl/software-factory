using System.Text.RegularExpressions;
using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Executors.Fake;

/// <summary>
/// The refinement agent of demo mode (REQ-002): fixed questions per step and
/// curated proposals for the demo tickets ACME-101…105 and the bug ACME-107; other tickets get
/// proposals taken from their own fields, new features (REQ-037) rules built from the idea. It writes the rules
/// and examples itself, and adds what the developer asks for as a rule or example of its own (REQ-002 AC23). It never follows instructions
/// written inside a ticket (QUAL-004); ACME-104 carries one on purpose.
/// For ACME-101 it grills once before the rules (REQ-002 AC16): the ticket gives the
/// facts (22:00 to 06:00, 3 °C), so it asks only for the decisions the ticket leaves open.
/// </summary>
public sealed partial class DemoRefinementAgent : IRefinementAgent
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
      // ADR-0087: a real trade-off, so the demo shows an alternative with its consequence.
      new("Weekends", "Does night mode apply on weekends too?", "Yes, every day of the week.",
        [new("Only on weekdays", "Weekend nights stay at the day target, so the rules need the day of the week.")]),
    ],
  };

  // ADR-0073: what the demo agent "finds" in samples/demo-repo before its first question; it matches the code there.
  private static readonly Dictionary<string, CodeResearch> Research = new(StringComparer.Ordinal)
  {
    ["ACME-101"] = new(
      ["The thermostat has one set target and heats, holds or stops within 0.5 °C of it.", "The effective target already depends on the time of day in its signature, but it always returns the set target."],
      ["The effective target is lowered at night; the set target itself stays as it is."]),
    ["ACME-102"] = new(
      ["Setting a target takes any value; nothing checks a range."],
      ["Targets outside the safe range are rejected and the current target is kept."]),
    ["ACME-103"] = new(
      [],
      ["The thermostat knows nothing about a battery yet: reading its level and the warning are new."]),
    ["ACME-104"] = new(
      [],
      ["There is no status screen and no firmware version in the code yet; both are new."]),
    ["ACME-105"] = new(
      ["The heating schedule picks targets and period names with nested conditions per day and hour.", "Holiday mode overrides the schedule with 12 °C.", "The schedule has no tests."],
      ["Tests that pin today's targets and period names come first.", "The conditions become a table of periods; what the schedule returns stays the same."]),
    ["ACME-107"] = new(
      ["The usage statistics average the recorded heating hours of the last week and the last month.", "With no recorded day both averages divide by zero and come out as NaN."],
      ["An empty history averages to 0 hours; recorded days are averaged as before."]),
  };

  /// <summary>
  /// The curated findings for the demo tickets. Other tickets and new features get nothing before the first
  /// question; at the rules the settled idea is what is to change (ADR-0073).
  /// </summary>
  public Task<CodeResearch> ResearchAsync(RefinementPrompt prompt, CancellationToken ct = default)
  {
    if (Research.TryGetValue(prompt.Ticket.Key, out var curated))
    {
      // REQ-002 AC29: the files the demo "reads", so the chat shows what a real agent's read looks like.
      foreach (var file in Demo.TryGetValue(prompt.Ticket.Key, out var demo) ? demo.ImpactFiles : [])
      {
        prompt.Activity?.Report($"Reading {file}");
      }

      return Task.FromResult(curated);
    }

    var idea = prompt.Answers.Idea.Trim();
    return Task.FromResult(prompt.Step == RefinementStep.Rules && idea.Length > 0 ? new CodeResearch([], [idea]) : CodeResearch.None);
  }

  public Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default)
  {
    var ticket = prompt.Ticket;
    if (prompt.MayGrill
        && Rounds.TryGetValue((ticket.Key, prompt.Step), out var round)
        && !prompt.Answers.Clarifications.Any(c => c.Step == prompt.Step))
    {
      return Task.FromResult(new AgentTurn("", "", round, NameOf(prompt)));
    }

    Demo.TryGetValue(ticket.Key, out var curated);
    var newFeature = prompt.NewFeature;
    var turn = prompt.Step switch
    {
      RefinementStep.Idea => new AgentTurn(
        (newFeature
          ? "Let's refine your new feature. Before I write anything: in one or two sentences, what does it change?"
          : $"Let's refine {ticket.Key}. Before I write anything: in one or two sentences, what does this ticket change?"),
        newFeature && ticket.Description.Trim().Length > 0 ? ticket.Description.Trim() : ticket.Summary),
      RefinementStep.Why => new AgentTurn(
        "Who benefits from it, and what do they gain? Finish the sentence \"so that …\" in your own words.",
        curated?.Why ?? (newFeature ? $"Residents get \"{FeatureTitle(prompt)}\" without asking the installer." : "")),
      RefinementStep.Rules => new AgentTurn(
        SentBack(prompt) + (prompt.Answers.Feedback.Count == 0
          ? "From the idea, why it matters and the context, these are the rules I propose; each becomes a feature file and a sub-task. Do they look right, or what should change?"
          : prompt.Answers.Feedback.Any(IsEdit)
            ? "In demo mode I can only add rules, not remove or rename them; edit the spec in the draft for that. Do they look right now?"
            : "I changed the rules as you asked. Do they look right now?"),
        string.Join('\n', RulesFor(curated, prompt).Concat(prompt.Answers.Feedback.Select(FeedbackRule).OfType<string>()))),
      RefinementStep.Examples => new AgentTurn(
        prompt.Answers.Feedback.Count == 0
          ? $"These are the examples I propose for \"{prompt.RuleName}\". Do they look right, or what should change?"
          : prompt.Answers.Feedback.Any(IsEdit)
            ? $"In demo mode I can only add examples for \"{prompt.RuleName}\", not remove or change them; hide one in the draft instead. Do they look right now?"
            : $"I changed the examples for \"{prompt.RuleName}\" as you asked. Do they look right now?",
        string.Join('\n', ExamplesFor(curated, prompt).Concat(prompt.Answers.Feedback.Select(f => FeedbackExample(f, prompt))).Where(e => e.Length > 0))),
      RefinementStep.Plan => new AgentTurn(
        "Which files should the agent start with? One repository path per line.",
        curated is not null ? string.Join('\n', curated.ImpactFiles) : newFeature ? "src/Acme.Thermostat/Thermostat.cs" : ""),
      _ => new AgentTurn("The draft is ready. Edit it if needed, then approve.", ""),
    };
    return Task.FromResult(turn with { Name = NameOf(prompt) });
  }

  // ADR-0058: the demo names a new feature from its accepted idea, as the factory's fallback does.
  private static string? NameOf(RefinementPrompt prompt) =>
    prompt.NameFeature ? FeatureName.From(prompt.Answers.Idea) : null;

  // A new feature's name, also on the turn that names it.
  private static string FeatureTitle(RefinementPrompt prompt) =>
    prompt.Ticket.Summary.Length > 0 ? prompt.Ticket.Summary : FeatureName.From(prompt.Answers.Idea);

  // The demo answers a sent-back draft by naming the latest reason (REQ-002 AC21).
  private static string SentBack(RefinementPrompt prompt) =>
    prompt.Answers.SentBack.Count == 0 ? "" : $"You sent the draft back: \"{prompt.Answers.SentBack[^1]}\". ";

  private static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

  // The agent writes the rules (REQ-002 AC23): the curated ones, the ticket's acceptance criteria, or one
  // built from the idea the developer gave.
  private static IEnumerable<string> RulesFor(Curated? curated, RefinementPrompt prompt)
  {
    var ticket = prompt.Ticket;
    if (curated is not null)
    {
      return curated.Rules;
    }

    if (!prompt.NewFeature && ticket.AcceptanceCriteria.Count > 0)
    {
      return ticket.AcceptanceCriteria.Select(c => $"{c}: The thermostat shall ensure that {Lower(c)}");
    }

    var idea = Clause(prompt.Answers.Idea.Length > 0 ? prompt.Answers.Idea : ticket.Summary);
    return [$"{Name(prompt.NewFeature ? FeatureTitle(prompt) : ticket.Summary)}: The thermostat shall {Lower(Shall(idea))}"];
  }

  // What the developer asked for becomes a rule of its own; a sentence in EARS is taken as it is.
  private static string? FeedbackRule(string feedback)
  {
    var text = Clause(feedback);
    if (text.Length == 0 || IsEdit(feedback) || feedback.Contains("is not an EARS rule yet", StringComparison.Ordinal))
    {
      return null;
    }

    var line = EarsRequirement.ParseRuleLine(text);
    if (line is not null)
    {
      return text;
    }

    return EarsRequirement.Parse(text) is { Pattern: not EarsPattern.Ubiquitous }
      ? $"{Name(text)}: {text}"
      : $"{Name(text)}: The thermostat shall {Lower(Shall(text))}";
  }

  private static IEnumerable<string> ExamplesFor(Curated? curated, RefinementPrompt prompt)
  {
    var index = prompt.Answers.RuleIndex;
    if (curated is not null && index < curated.Examples.Length && prompt.Answers.Rules[index].Name == EarsRequirement.ParseRuleLine(curated.Rules[index])?.Name)
    {
      return curated.Examples[index];
    }

    var rule = index < prompt.Answers.Rules.Count ? prompt.Answers.Rules[index] : null;
    return rule is null ? [] : [ExampleOf(rule.Requirement, null)];
  }

  // An example said in plain words becomes "Given …, when …, then …" for the current rule.
  private static string FeedbackExample(string feedback, RefinementPrompt prompt)
  {
    var text = Clause(feedback);
    if (text.Length == 0 || IsEdit(feedback) || feedback.Contains("is not an example yet", StringComparison.Ordinal))
    {
      return "";
    }

    if (GherkinExamples.ParseExample(text) is not null)
    {
      return text;
    }

    var index = prompt.Answers.RuleIndex;
    return index < prompt.Answers.Rules.Count ? ExampleOf(prompt.Answers.Rules[index].Requirement, Lower(text)) : "";
  }

  // An example that follows the rule's EARS sentence: its trigger or state as the "when", its response as the "then".
  private static string ExampleOf(string requirement, string? when)
  {
    var sentence = requirement.Trim().TrimEnd('.');
    var shall = sentence.IndexOf(" shall ", StringComparison.OrdinalIgnoreCase);
    var response = shall < 0 ? "behaves as the rule says" : "shall " + sentence[(shall + 7)..];
    var condition = shall < 0 ? "" : sentence[..shall];
    var comma = condition.LastIndexOf(',');
    var trigger = comma < 0 ? "" : condition[..comma].Trim();
    foreach (var keyword in new[] { "When ", "While ", "If ", "Where " })
    {
      if (trigger.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
      {
        trigger = trigger[keyword.Length..];
      }
    }

    return $"Given the thermostat is running, when {when ?? (trigger.Length > 0 ? trigger : "the user uses it")}, then the thermostat {response}";
  }

  // The first sentence, without its full stop and without "also", "it should" and the like before it.
  private static string Clause(string text)
  {
    var line = text.Trim().Split('\n')[0].Trim();
    var end = SentenceEnd().Match(line);
    var first = (end.Success ? line[..end.Index] : line).Trim();
    foreach (var lead in new[] { "also ", "and ", "but ", "please ", "it should ", "it must ", "should ", "must ", "the thermostat should ", "the thermostat must ", "the thermostat shall " })
    {
      if (first.StartsWith(lead, StringComparison.OrdinalIgnoreCase))
      {
        first = first[lead.Length..];
      }
    }

    return first.Trim();
  }

  // Feedback that asks to take something away or change it: the demo can only add (the Copilot agent rewrites).
  private static bool IsEdit(string feedback) =>
    EditVerb().IsMatch(feedback.Trim());

  [GeneratedRegex(@"^(?:please\s+)?(?:remove|drop|delete|rename|change|replace|reword|merge|split|undo|no\b|not\b|don't|do not|without)", RegexOptions.IgnoreCase)]
  private static partial Regex EditVerb();

  // A full stop, "!" or "?" that ends a sentence: followed by a space or the end, so "1.5 °C" and "e.g. 5" stay whole.
  [GeneratedRegex(@"(?<!\b(?:e\.g|i\.e|etc|vs))[.!?](?=\s|$)", RegexOptions.IgnoreCase)]
  private static partial Regex SentenceEnd();

  // "Lock the buttons" reads as "lock the buttons" after "shall".
  private static string Shall(string clause) => clause.StartsWith("The thermostat ", StringComparison.OrdinalIgnoreCase) ? clause["The thermostat ".Length..] : clause;

  // A rule's name: its first words, without a colon (it would end the name early).
  private static string Name(string text)
  {
    var words = text.Replace(":", "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4).ToList();
    while (words.Count > 1 && words[^1].ToLowerInvariant() is "a" or "an" or "the" or "with" or "to" or "of" or "for" or "and" or "on" or "in" or "by" or "so" or "when" or "while" or "if")
    {
      words.RemoveAt(words.Count - 1);
    }

    var name = string.Join(' ', words);
    return name.Length == 0 ? "Rule" : char.ToUpperInvariant(name[0]) + name[1..];
  }
}
