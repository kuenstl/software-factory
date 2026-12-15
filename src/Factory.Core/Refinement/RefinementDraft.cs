using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>One check of the Definition of Ready.</summary>
public sealed record ReadyCheck(string Label, bool Met);

/// <summary>
/// Builds the draft from the answers and checks the Definition of Ready
/// (REQ-002 AC2, AC5, AC9; business rules). Pure.
/// </summary>
public static class RefinementDraft
{
  /// <summary>Fills spec, feature files and sub-tasks from the answers; marks the refinement Drafted.</summary>
  /// <param name="hide">Whether hidden scenarios are on (REQ-038 AC10): off, no example is hidden.</param>
  public static void Build(Domain.Refinement refinement, Ticket ticket, bool hide = true)
  {
    var answers = refinement.Answers;
    foreach (var rule in answers.Rules)
    {
      rule.Hidden = hide ? DefaultHidden(rule) : [];
    }

    (refinement.VisibleScenarios, refinement.HiddenScenarios) = Scenarios(ticket, answers);
    var files = FeatureFileNames(ticket, answers);
    refinement.SubTasks = answers.Rules
        .Select((rule, i) => new SubTask
        {
          Summary = SubTaskSummary(rule),
          Description = string.Join('\n', SubTaskLines(rule, files[i])
              .Concat(answers.Clarifications.Where(c => c.Rule == rule.Name && !c.IsOpen).Select(c => $"- Decided: {c.Title}: {c.Answer.Trim()}"))),
        })
        .ToList();
    refinement.Spec = Spec(ticket, answers, refinement.Context);
    refinement.State = RefinementState.Drafted;
  }

  /// <summary>The comment's line about sub-tasks (REQ-002 AC10): they follow with the plan.</summary>
  public const string SubTasksFollow = "Sub-tasks follow when the plan is approved.";

  /// <summary>The longest sub-task title; Jira allows 255 characters, a title should read at a glance.</summary>
  public const int MaxSubTaskSummary = 150;

  /// <summary>
  /// A sub-task's title says what the rule requires, not only its name (REQ-002 AC26): "name: EARS sentence",
  /// shortened at a word to <see cref="MaxSubTaskSummary"/> characters; the name alone when the rule has no sentence.
  /// </summary>
  public static string SubTaskSummary(RuleAnswer rule)
  {
    var name = rule.Name.Trim();
    var requirement = rule.Requirement.Trim().TrimEnd('.');
    var text = requirement.Length == 0 ? name : name.Length == 0 ? requirement : $"{name}: {requirement}";
    return ShortSummary(text, name.Length);
  }

  /// <summary>
  /// A sub-task title of at most <see cref="MaxSubTaskSummary"/> characters: the text, or the text shortened at a word
  /// after its first <paramref name="keep"/> characters, with "…".
  /// </summary>
  public static string ShortSummary(string text, int keep = 0)
  {
    if (text.Length <= MaxSubTaskSummary)
    {
      return text;
    }

    var cut = text.LastIndexOf(' ', MaxSubTaskSummary - 1);
    return text[..(cut > keep ? cut : MaxSubTaskSummary - 1)].TrimEnd(' ', ',', ';', ':') + "…";
  }

  /// <summary>The last example of a rule with two or more is hidden by default (REQ-038 AC4).</summary>
  public static List<int> DefaultHidden(RuleAnswer rule) => rule.Examples.Count >= 2 ? [rule.Examples.Count - 1] : [];

  /// <summary>
  /// The visible feature file of every rule and the hidden one of every rule with hidden examples,
  /// named after the ticket (REQ-002 AC9, REQ-038 AC3). A new feature without a key yet uses
  /// <c>new</c>; its approval names them again after the created issue (REQ-037 AC8).
  /// </summary>
  /// <param name="hide">Whether hidden scenarios are on (REQ-038 AC10): off, every example is visible and there is no hidden file.</param>
  public static (List<FeatureFile> Visible, List<FeatureFile> Hidden) Scenarios(Ticket ticket, RefinementAnswers answers, bool hide = true)
  {
    var key = KeyOf(ticket);
    var names = FeatureFileNames(ticket, answers);
    var visible = new List<FeatureFile>();
    var hidden = new List<FeatureFile>();
    for (var i = 0; i < answers.Rules.Count; i++)
    {
      var rule = answers.Rules[i];
      var examples = rule.Examples.Select((text, n) => (text, n)).ToList();
      var shown = examples.Where(e => !hide || !rule.Hidden.Contains(e.n)).Select(e => e.text).ToList();
      var kept = examples.Where(e => hide && rule.Hidden.Contains(e.n)).Select(e => e.text).ToList();
      visible.Add(new FeatureFile { FileName = names[i], Content = GherkinExamples.Feature(key, ticket.Summary, answers.Why, rule.Name, shown, rule.Requirement) });
      if (kept.Count > 0)
      {
        hidden.Add(new FeatureFile { FileName = names[i], Content = GherkinExamples.Feature(key, ticket.Summary, answers.Why, rule.Name, kept, rule.Requirement) });
      }
    }

    return (visible, hidden);
  }

  /// <summary>
  /// Hides or shows one example of a draft (REQ-038 AC4) and rebuilds the feature files. Spec and
  /// sub-tasks name only the files, so they stay as edited.
  /// </summary>
  /// <param name="hide">Whether hidden scenarios are on (REQ-038 AC10): off, hiding an example is refused.</param>
  public static void SetHidden(Domain.Refinement refinement, Ticket ticket, int rule, int example, bool hidden, bool hide = true)
  {
    if (hidden && !hide)
    {
      throw new InvalidOperationException(HiddenOff);
    }

    var rules = refinement.Answers.Rules;
    if (rule < 0 || rule >= rules.Count || example < 0 || example >= rules[rule].Examples.Count)
    {
      throw new ArgumentOutOfRangeException(nameof(example), $"Rule {rule + 1} has no example {example + 1}.");
    }

    var marks = rules[rule].Hidden.Where(i => i != example).ToList();
    if (hidden)
    {
      marks.Add(example);
    }

    // New lists, so EF Core sees the JSON columns change.
    rules[rule].Hidden = marks.Order().ToList();
    refinement.Answers.Rules = rules.ToList();
    (refinement.VisibleScenarios, refinement.HiddenScenarios) = Scenarios(ticket, refinement.Answers, hide);
  }

  /// <summary>Why an example cannot be hidden while hidden scenarios are off (REQ-038 AC10).</summary>
  public const string HiddenOff = "Hidden scenarios are turned off on this factory (Factory:Scenarios:Hidden).";

  /// <summary>
  /// Shows every example of a draft built while hidden scenarios were on (REQ-038 AC10): the marks are cleared and the
  /// feature files rebuilt, so the draft has no hidden scenario left. Spec and sub-tasks name only the files and stay.
  /// </summary>
  public static void ShowAll(Domain.Refinement refinement, Ticket ticket)
  {
    foreach (var rule in refinement.Answers.Rules)
    {
      rule.Hidden = [];
    }

    // New lists, so EF Core sees the JSON columns change.
    refinement.Answers.Rules = refinement.Answers.Rules.ToList();
    (refinement.VisibleScenarios, refinement.HiddenScenarios) = Scenarios(ticket, refinement.Answers);
  }

  private static string KeyOf(Ticket ticket) => ticket.Key.Length > 0 ? ticket.Key : "new";

  private static IReadOnlyList<string> FeatureFileNames(Ticket ticket, RefinementAnswers answers) =>
      GherkinExamples.FeatureFileNames(KeyOf(ticket), answers.Rules.Select(r => r.Name).ToList());

  private static IEnumerable<string> SubTaskLines(RuleAnswer rule, string file) =>
      rule.Requirement.Length > 0
          ? [$"- Rule: {rule.Requirement}", $"- Scenarios: {BundleFeatures}/{file}"]
          : [$"- Scenarios: {BundleFeatures}/{file}"];

  /// <summary>The bundle folder of the visible feature files; kept equal to <c>BundleFiles.Features</c>.</summary>
  private const string BundleFeatures = "features";

  /// <summary>The spec in the shape of <c>factory/refinement/spec-template.md</c>.</summary>
  /// <param name="context">The context it was refined with, listed by kind and reference only (REQ-037 AC6).</param>
  public static string Spec(Ticket ticket, RefinementAnswers answers, IReadOnlyList<ContextItem>? context = null)
  {
    var lines = new List<string>
        {
            ticket.Key.Length > 0 ? $"# Spec: {ticket.Key} — {ticket.Summary}" : $"# Spec: {ticket.Summary}",
            "",
            "## Idea",
            "",
            answers.Idea,
            "",
            "## Why",
            "",
            answers.Why,
            "",
            "## Rules",
        };
    var files = FeatureFileNames(ticket, answers);
    for (var i = 0; i < answers.Rules.Count; i++)
    {
      var rule = answers.Rules[i];
      lines.Add("");
      lines.Add($"### Rule {i + 1}: {rule.Name}");
      lines.Add("");
      if (EarsRequirement.Parse(rule.Requirement) is { } ears)
      {
        lines.Add(ears.Sentence);
        lines.Add("");
        lines.Add($"- Pattern: {EarsRequirement.Label(ears.Pattern)}");
      }

      // The examples are in the feature files: hidden ones must never reach the spec (REQ-038 AC6).
      lines.Add($"- Scenarios: `{BundleFeatures}/{files[i]}`");
    }

    if (context is { Count: > 0 })
    {
      lines.AddRange(["", "## Context", ""]);
      lines.AddRange(context.Select(c => $"- {RefinementContext.Label(c)}" + (c.Kind == ContextKind.File ? "" : $": {c.Title.ReplaceLineEndings(" ")}")));
    }

    lines.AddRange(["", "## Out of scope", "", "- Anything not covered by a rule above.", ""]);
    return string.Join('\n', lines) + "\n" + DecisionSections(answers);
  }

  /// <summary>The heading of the spec's code seam section (REQ-qj87 AC4).</summary>
  public const string CodeSeamHeading = "## Code seam";

  /// <summary>
  /// The spec with its "Code seam" section set to <paramref name="seam"/>, in front of "Out of scope"; without a seam
  /// the section goes (REQ-qj87 AC4, ADR-phw6). The agent gets the signatures, never the hidden examples.
  /// </summary>
  public static string WithCodeSeam(string spec, IReadOnlyList<string> seam)
  {
    var text = spec.Replace("\r\n", "\n");
    var start = text.IndexOf("\n" + CodeSeamHeading + "\n", StringComparison.Ordinal);
    if (start >= 0)
    {
      var next = text.IndexOf("\n## ", start + CodeSeamHeading.Length + 2, StringComparison.Ordinal);
      text = text[..(start + 1)] + (next >= 0 ? text[(next + 1)..] : "");
    }

    if (seam.Count == 0)
    {
      return text;
    }

    var section = string.Join('\n', new[] { CodeSeamHeading, "", "The hidden acceptance scenarios call this code; add it with exactly these names and parameters:", "" }
      .Concat(seam.Select(s => $"- `{s.ReplaceLineEndings(" ").Trim()}`"))) + "\n\n";
    var at = text.IndexOf("\n## Out of scope\n", StringComparison.Ordinal);
    return at >= 0 ? text[..(at + 1)] + section + text[(at + 1)..] : text.TrimEnd() + "\n\n" + section;
  }

  /// <summary>
  /// The "Decisions" and "Open questions" sections of the spec, from the grilling
  /// (REQ-002 AC20). They close the spec, so <see cref="ResolveOpenQuestion"/> can redo them.
  /// </summary>
  public static string DecisionSections(RefinementAnswers answers)
  {
    var decided = answers.Clarifications.Where(c => !c.IsOpen).ToList();
    var open = answers.Clarifications.Where(c => c.IsOpen).ToList();
    var lines = new List<string> { DecisionsHeading, "" };
    lines.AddRange(decided.Count == 0 ? ["- None."] : decided.Select(c => $"- {Label(c)}: {c.Answer.Trim()}" + TurnedDown(c)));
    lines.AddRange(["", "## Open questions", ""]);
    lines.AddRange(open.Count == 0
        ? ["- None."]
        : open.Select(c => $"- {Label(c)}: {c.Question}" + Offered(c)));
    return string.Join('\n', lines) + "\n";
  }

  // ADR-k2d5: a decision on a question with alternatives says what it was chosen over.
  private static string TurnedDown(Clarification c)
  {
    if (c.Alternatives.Count == 0)
    {
      return "";
    }

    var options = new[] { c.Recommendation }.Concat(c.Alternatives.Select(a => a.Answer))
        .Where(o => o.Length > 0 && !RefinementConversation.SameAnswer(o, c.Answer))
        .ToList();
    return options.Count == 0 ? "" : $" (instead of: {string.Join("; ", options)})";
  }

  // An open question keeps the answers the agent offered, so the reader of the spec sees the choice.
  private static string Offered(Clarification c)
  {
    var parts = new List<string>();
    if (c.Recommendation.Length > 0)
    {
      parts.Add($"recommended: {c.Recommendation}");
    }

    parts.AddRange(c.Alternatives.Select(a => a.Consequence.Length > 0 ? $"or: {a.Answer} ({a.Consequence})" : $"or: {a.Answer}"));
    return parts.Count == 0 ? "" : $" ({string.Join("; ", parts)})";
  }

  /// <summary>
  /// Answers the open question at <paramref name="index"/> of <see cref="RefinementAnswers.Clarifications"/>
  /// in the draft (REQ-002 AC20), and redoes the spec's decision sections; text above them stays as edited.
  /// </summary>
  public static void ResolveOpenQuestion(Domain.Refinement refinement, int index, string answer)
  {
    var clarifications = refinement.Answers.Clarifications;
    if (index < 0 || index >= clarifications.Count)
    {
      throw new ArgumentOutOfRangeException(nameof(index), $"There is no question {index}.");
    }

    if (answer.Trim().Length == 0)
    {
      throw new ArgumentException("An answer is required.", nameof(answer));
    }

    var clarification = clarifications[index];
    clarification.Answer = answer.Trim();
    var rule = refinement.Answers.Rules.FindIndex(r => r.Name == clarification.Rule);
    if (rule >= 0 && rule < refinement.SubTasks.Count)
    {
      var subTask = refinement.SubTasks[rule];
      subTask.Description = subTask.Description.TrimEnd() + (subTask.Description.Trim().Length > 0 ? "\n" : "") + $"- Decided: {clarification.Title}: {clarification.Answer}";
      // A new list, so EF Core sees the JSON column change.
      refinement.SubTasks = refinement.SubTasks.ToList();
    }

    // The last heading at the start of a line: rule names or edits above may contain the same text.
    var at = refinement.Spec.LastIndexOf("\n" + DecisionsHeading + "\n", StringComparison.Ordinal);
    var head = at >= 0 ? refinement.Spec[..(at + 1)] : refinement.Spec.TrimEnd() + "\n\n";
    refinement.Spec = head + DecisionSections(refinement.Answers);
  }

  private const string DecisionsHeading = "## Decisions";

  private static string Label(Clarification c) => c.Rule is { Length: > 0 } rule ? $"{c.Title} ({rule})" : c.Title;

  /// <summary>The Definition of Ready, decided by the product owner on 2026-11-20; open questions added and impact files left to the Plan station on 2026-12-10 (ADR-0048).</summary>
  /// <param name="hide">Whether hidden scenarios are on (REQ-038 AC10): off, see <see cref="WithHiddenOff"/>.</param>
  public static IReadOnlyList<ReadyCheck> DefinitionOfReady(Domain.Refinement refinement, bool hide = true)
  {
    if (!hide)
    {
      return WithHiddenOff(DefinitionOfReady(refinement));
    }

    var rules = refinement.Answers.Rules;
    List<ReadyCheck> checks =
    [
        new ReadyCheck("Why it matters is written", refinement.Answers.Why.Trim().Length > 0),
            new ReadyCheck("At least one rule", rules.Count > 0),
            new ReadyCheck("Every rule has an example", rules.Count > 0 && rules.All(r => r.Examples.Count > 0 && r.Examples.All(e => GherkinExamples.ParseExample(e) is not null))),
            new ReadyCheck("Every open question is answered", refinement.Answers.Clarifications.All(c => !c.IsOpen)),
            new ReadyCheck("Every rule is written in EARS", rules.Count > 0 && rules.All(r => EarsRequirement.Parse(r.Requirement) is not null)),
            new ReadyCheck(KeepsVisibleExample, rules.Count > 0 && rules.All(r => r.Examples.Where((_, i) => !r.Hidden.Contains(i)).Any())),
        ];
    // The check against today's code (REQ-002 AC22, ADR-0050, ADR-0081, ADR-k99k).
    checks.AddRange(ScenarioChecks.Ready(refinement));

    return checks;
  }

  /// <summary>The ready check that every rule keeps a visible example (REQ-038 AC5).</summary>
  public const string KeepsVisibleExample = "Every rule keeps a visible example";

  /// <summary>
  /// The Definition of Ready while hidden scenarios are off (REQ-038 AC10): without the check against today's code, and
  /// every rule keeps a visible example, since every example is visible ("Every rule has an example" still counts).
  /// </summary>
  public static IReadOnlyList<ReadyCheck> WithHiddenOff(IEnumerable<ReadyCheck> checks) =>
    checks.Where(c => !ScenarioChecks.Labels.Contains(c.Label))
      .Select(c => c.Label == KeepsVisibleExample ? c with { Met = true } : c)
      .ToList();

  /// <summary>What a spec comment says after an approval was withdrawn (REQ-002 AC36, ADR-r836).</summary>
  public const string ReplacesEarlierSpec = "It replaces the spec approved earlier, whose approval was withdrawn.";

  /// <summary>
  /// The comment written to the ticket on approval: the spec and the visible feature files, never a hidden scenario.
  /// Feature files are Jira <c>{code}</c> blocks, or Markdown fences on GitHub (REQ-039). Sub-tasks follow when the
  /// plan is approved (REQ-034 AC16, ADR-d6mj), so the comment lists none.
  /// After a withdrawn approval it says that it replaces the earlier spec comment (REQ-002 AC36).
  /// </summary>
  public static string JiraComment(Domain.Refinement refinement, string approvedBy, bool markdown = false)
  {
    var (open, close) = markdown ? ("```gherkin", "```") : ("{code}", "{code}");
    var lines = new List<string> { $"Spec approved by {approvedBy} in the Software Factory." };
    if (refinement.WithdrawnAt is not null)
    {
      // REQ-002 AC36 (ADR-r836): the earlier spec comment stays in the tracker; this one replaces it.
      lines.Add(ReplacesEarlierSpec);
    }

    lines.AddRange(["", refinement.Spec.TrimEnd(), ""]);
    foreach (var feature in refinement.VisibleScenarios)
    {
      lines.AddRange([$"{BundleFeatures}/{feature.FileName}:", open, feature.Content.TrimEnd(), close, ""]);
    }

    lines.Add(SubTasksFollow);
    lines.Add("");
    lines.Add($"Hidden acceptance scenarios: {refinement.HiddenScenarios.Count}, kept in the orchestrator.");
    return string.Join('\n', lines);
  }
}
