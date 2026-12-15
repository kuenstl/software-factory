using System.Text.RegularExpressions;
using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>The result of one answer: accepted, or refused with a hint.</summary>
public sealed record ReplyOutcome(bool Accepted, string? Problem = null)
{
  public static readonly ReplyOutcome Ok = new(true);

  public static ReplyOutcome Refused(string problem) => new(false, problem);
}

/// <summary>
/// The refinement conversation as a small state machine (REQ-002 AC3, AC7, AC8).
/// Pure: it records answers and moves between steps; asking the agent and
/// saving are the caller's job.
/// </summary>
public static partial class RefinementConversation
{
  /// <summary>At most this many grilling rounds per step, per rule in the Examples step (REQ-002 AC18).</summary>
  public const int MaxRounds = 3;

  /// <summary>Shown when a reply answers no question of the open round (REQ-002 AC17).</summary>
  public const string RoundHint = "Answer with one numbered line per question, for example \"1. yes\" or \"2. no, only on weekdays\". \"yes\" accepts my recommendation. Or move on and keep the questions open.";

  /// <summary>Records <paramref name="answer"/> for the open round or the current step and moves on, or refuses it.</summary>
  public static ReplyOutcome Answer(Domain.Refinement refinement, string answer, DateTimeOffset now)
  {
    if (refinement.State == RefinementState.Approved || refinement.Step == RefinementStep.Done)
    {
      return ReplyOutcome.Refused("The conversation is finished; edit the draft instead.");
    }

    var text = answer.Trim();
    if (text.Length == 0)
    {
      return ReplyOutcome.Refused("Write an answer, or send the proposal as it is.");
    }

    var answers = refinement.Answers;
    if (answers.Round.Count > 0)
    {
      return AnswerRound(refinement, answer, now);
    }

    switch (refinement.Step)
    {
      case RefinementStep.Idea:
        answers.Idea = text;
        break;
      case RefinementStep.Why:
        answers.Why = text;
        break;
      // The agent writes the rules and the examples; the developer takes them, writes them out, or says
      // in plain words what to change (REQ-002 AC23, ADR-0053).
      case RefinementStep.Rules:
        if (!TakesProposal(refinement, text, out var proposedRules))
        {
          return Revise(refinement, answer, text, now);
        }

        var lines = Lines(proposedRules).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        var notEars = lines.FirstOrDefault(l => EarsRequirement.ParseRuleLine(l) is null);
        if (notEars is not null)
        {
          return Refuse(refinement, answer, text, proposedRules, $"\"{notEars}\" is not an EARS rule yet. {EarsRequirement.Hint}", EarsRequirement.Hint, now);
        }

        answers.Rules = lines.Select(EarsRequirement.ParseRuleLine)
            .Select(r => new RuleAnswer { Name = r!.Name, Requirement = r.Rule.Sentence })
            .ToList();
        answers.RuleIndex = 0;
        break;
      case RefinementStep.Examples:
        if (!TakesProposal(refinement, text, out var proposedExamples))
        {
          return Revise(refinement, answer, text, now);
        }

        var examples = Lines(proposedExamples).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        var bad = examples.FirstOrDefault(e => GherkinExamples.ParseExample(e) is null);
        if (bad is not null)
        {
          return Refuse(refinement, answer, text, proposedExamples, $"\"{bad}\" is not an example yet. {GherkinExamples.ExampleHint}", GherkinExamples.ExampleHint, now);
        }

        answers.Rules[answers.RuleIndex].Examples = examples;
        break;
      // No longer asked (ADR-0048): only a refinement saved at this step still answers it.
      case RefinementStep.Plan:
        var files = Lines(text).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        var invalid = files.FirstOrDefault(f => !IsRepositoryPath(f));
        if (invalid is not null)
        {
          return ReplyOutcome.Refused($"\"{invalid}\" is not a repository path; use paths like src/Acme.Thermostat/Thermostat.cs.");
        }

        refinement.ImpactFiles = files;
        break;
    }

    refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
    refinement.Step = Next(refinement);
    return ReplyOutcome.Ok;
  }

  /// <summary>Whether <paramref name="answer"/> takes the agent's proposal as it is, like "yes" or "looks right" (REQ-002 AC23).</summary>
  public static bool IsAcceptance(string answer) =>
      answer.Trim().TrimEnd('.', '!').Trim().ToLowerInvariant()
          is "yes" or "y" or "ok" or "okay" or "agreed" or "ja" or "j" or "looks right" or "looks good" or "lgtm" or "correct" or "accept" or "take it" or "take them";

  // "yes" takes the agent's proposal, and text with the form's keywords is rules or examples written out;
  // anything else is feedback on the proposal (REQ-002 AC23).
  private static bool TakesProposal(Domain.Refinement refinement, string text, out string proposal)
  {
    if (IsAcceptance(text) && refinement.Suggestion.Trim().Length > 0)
    {
      proposal = refinement.Suggestion;
      return true;
    }

    proposal = text;
    var lines = Lines(text).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0);
    return refinement.Step == RefinementStep.Rules ? lines.Any(LooksLikeRule) : lines.Any(LooksLikeExample);
  }

  // A rule written out: "<name>: … shall …", or a sentence that opens like an EARS pattern ("The …",
  // "When …", "While …", "If …", "Where …") and says "shall". "it shall also beep" is feedback.
  private static bool LooksLikeRule(string line)
  {
    var shall = line.IndexOf(" shall ", StringComparison.OrdinalIgnoreCase);
    if (shall < 0)
    {
      return false;
    }

    var colon = line.IndexOf(':');
    return (colon > 0 && colon < shall) || EarsOpening().IsMatch(line);
  }

  // An example written out opens with "Given" and goes on to "when" or "then"; "Given that …" is prose.
  private static bool LooksLikeExample(string line) =>
      line.StartsWith("Given ", StringComparison.OrdinalIgnoreCase)
      && !line.StartsWith("Given that ", StringComparison.OrdinalIgnoreCase)
      && (line.Contains(',') || line.Contains(" when ", StringComparison.OrdinalIgnoreCase) || line.Contains(" then ", StringComparison.OrdinalIgnoreCase));

  [GeneratedRegex(@"^(?:the|when|while|if|where)\s", RegexOptions.IgnoreCase)]
  private static partial Regex EarsOpening();

  // Feedback: the agent proposes the step again with it (REQ-002 AC23).
  private static ReplyOutcome Revise(Domain.Refinement refinement, string answer, string feedback, DateTimeOffset now)
  {
    refinement.Answers.Feedback = [.. refinement.Answers.Feedback, feedback];
    refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
    refinement.Suggestion = "";
    return ReplyOutcome.Ok;
  }

  // Rules or examples the developer wrote that do not parse are refused with the form's hint (REQ-002 AC8);
  // a proposal of the agent's that does not parse goes back to the agent with the hint instead.
  private static ReplyOutcome Refuse(Domain.Refinement refinement, string answer, string text, string proposal, string message, string hint, DateTimeOffset now)
  {
    if (!ReferenceEquals(proposal, text))
    {
      return Revise(refinement, answer, message, now);
    }

    refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
    refinement.Messages.Add(Message(ChatAuthor.Agent, message, now));
    return ReplyOutcome.Refused(hint);
  }

  /// <summary>Whether the agent has proposed the current step's rules or examples and waits for "yes" or a change (REQ-002 AC23).</summary>
  public static bool AwaitsConfirmation(Domain.Refinement refinement) =>
      refinement.State == RefinementState.Grilling
      && refinement.Step is RefinementStep.Rules or RefinementStep.Examples
      && refinement.Answers.Round.Count == 0
      && refinement.Suggestion.Trim().Length > 0;

  /// <summary>The rule whose examples are asked for next, when in the Examples step.</summary>
  public static string? CurrentRule(Domain.Refinement refinement) =>
      refinement.Step == RefinementStep.Examples && refinement.Answers.RuleIndex < refinement.Answers.Rules.Count
          ? refinement.Answers.Rules[refinement.Answers.RuleIndex].Name
          : null;

  /// <summary>Whether the agent may ask a grilling round now: no round is open and the step has rounds left.</summary>
  public static bool MayGrill(Domain.Refinement refinement) =>
      refinement.State == RefinementState.Grilling
      && refinement.Step != RefinementStep.Done
      && refinement.Answers.Round.Count == 0
      && refinement.Answers.Rounds < MaxRounds;

  /// <summary>
  /// Records the agent's turn: a grilling round when it brings one and grilling is allowed
  /// (REQ-002 AC16), otherwise the question and proposal for the current step. A <paramref name="note"/>
  /// (such as which issues joined the context, REQ-037 AC12) opens the turn either way.
  /// </summary>
  public static void Ask(Domain.Refinement refinement, AgentTurn turn, DateTimeOffset now, string note = "")
  {
    var lead = note.Trim().Length == 0 ? "" : note.Trim() + " ";
    var round = (turn.Round ?? []).Where(q => q.Question.Trim().Length > 0).ToList();
    if (round.Count > 0 && MayGrill(refinement))
    {
      AskRound(refinement, round, now, lead);
      return;
    }

    // A round that is not allowed may come without a question: ask for the step instead of saying nothing.
    var question = turn.Question.Trim().Length > 0 ? turn.Question : StepQuestion(refinement);

    // The rules and examples are the agent's proposal, shown in its turn for the developer to confirm (REQ-002 AC23).
    var proposal = refinement.Step is RefinementStep.Rules or RefinementStep.Examples && turn.Suggestion.Trim().Length > 0
        ? $"{lead}{question.TrimEnd()}\n\n{turn.Suggestion.Trim()}"
        : lead + question;
    refinement.Messages.Add(Message(ChatAuthor.Agent, proposal, now));
    refinement.Suggestion = turn.Suggestion;
  }

  private static string StepQuestion(Domain.Refinement refinement) => refinement.Step switch
  {
    RefinementStep.Idea => "What does this ticket change?",
    RefinementStep.Why => "Who benefits from it, and what do they gain?",
    RefinementStep.Rules => "These are the rules I propose; each becomes a feature file. Do they look right, or what should change?",
    RefinementStep.Examples => $"These are the examples I propose for \"{CurrentRule(refinement)}\". Do they look right, or what should change?",
    _ => "Which files should the agent start with? One repository path per line.",
  };

  /// <summary>
  /// Ends the grilling of the current step (REQ-002 AC19): the open round's questions
  /// become open questions, and no further round is asked in this step.
  /// </summary>
  public static ReplyOutcome MoveOn(Domain.Refinement refinement, DateTimeOffset now)
  {
    var answers = refinement.Answers;
    if (refinement.State != RefinementState.Grilling || answers.Round.Count == 0)
    {
      return ReplyOutcome.Refused("There is no round of questions to move on from.");
    }

    var count = answers.Round.Count;
    answers.Clarifications = [.. answers.Clarifications, .. answers.Round.Select(Copy)];
    answers.Round = [];
    answers.Rounds = MaxRounds;
    refinement.Messages.Add(Message(ChatAuthor.User, count == 1 ? "Move on; keep the question open." : $"Move on; keep the {count} questions open.", now));
    return ReplyOutcome.Ok;
  }

  private static void AskRound(Domain.Refinement refinement, IReadOnlyList<GrillQuestion> round, DateTimeOffset now, string lead)
  {
    var answers = refinement.Answers;
    var rule = CurrentRule(refinement);
    answers.Round = round
        .Select(q => new Clarification
        {
          Step = refinement.Step,
          Rule = rule,
          Title = q.Title.Trim().Length > 0 ? q.Title.Trim() : "Question",
          Question = q.Question.Trim(),
          Recommendation = q.Recommendation.Trim(),
          Alternatives = Alternatives(q),
        })
        .ToList();
    answers.Rounds++;
    var subject = refinement.Step switch
    {
      RefinementStep.Idea => "the idea",
      RefinementStep.Why => "why it matters",
      RefinementStep.Rules => "the rules",
      RefinementStep.Examples => $"examples for \"{rule}\"",
      _ => "the files to start with",
    };
    var lines = new List<string> { lead + (round.Count == 1 ? $"Before I propose {subject}, one question:" : $"Before I propose {subject}, {round.Count} questions:"), "" };
    for (var i = 0; i < answers.Round.Count; i++)
    {
      var q = answers.Round[i];
      lines.Add($"{i + 1}. {q.Title}: {q.Question}");
      if (q.Recommendation.Length > 0)
      {
        lines.Add($"   Recommended: {q.Recommendation}");
      }

      lines.AddRange(q.Alternatives.Select(a => a.Consequence.Length > 0 ? $"   Or: {a.Answer} — {a.Consequence}" : $"   Or: {a.Answer}"));
    }

    refinement.Messages.Add(Message(ChatAuthor.Agent, string.Join('\n', lines), now));
    refinement.Suggestion = string.Join('\n', answers.Round.Select((_, i) => $"{i + 1}. yes"));
  }

  // REQ-002 AC17: numbered lines answer their question; "yes" takes the recommendation;
  // questions left out become open questions.
  private static ReplyOutcome AnswerRound(Domain.Refinement refinement, string answer, DateTimeOffset now)
  {
    var answers = refinement.Answers;
    var given = new Dictionary<int, string>();
    var outOfRange = false;
    foreach (var line in Lines(answer))
    {
      var match = NumberedLine().Match(line);
      if (!match.Success || !int.TryParse(match.Groups[1].Value, out var number))
      {
        continue;
      }

      if (number < 1 || number > answers.Round.Count)
      {
        given.Clear();
        outOfRange = true;
        break;
      }

      if (match.Groups[2].Value.Trim().Length > 0)
      {
        given[number - 1] = match.Groups[2].Value.Trim();
      }
    }

    if (given.Count == 0 && answers.Round.Count == 1 && !outOfRange)
    {
      given[0] = answer.Trim();
    }

    if (given.Count == 0)
    {
      refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
      refinement.Messages.Add(Message(ChatAuthor.Agent, RoundHint, now));
      return ReplyOutcome.Refused(RoundHint);
    }

    var asked = answers.Round.Select((q, i) =>
    {
      var copy = Copy(q);
      if (given.TryGetValue(i, out var reply))
      {
        copy.Answer = IsYes(reply) && q.Recommendation.Length > 0
          ? q.Recommendation
          : q.Alternatives.FirstOrDefault(a => SameAnswer(a.Answer, reply))?.Answer ?? reply;
      }

      return copy;
    });
    answers.Clarifications = [.. answers.Clarifications, .. asked];
    answers.Round = [];
    refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
    return ReplyOutcome.Ok;
  }

  private static bool IsYes(string reply) => IsAcceptance(reply);

  /// <summary>At most <see cref="MaxAlternatives"/> alternatives with an answer, none the same as the recommendation or another (ADR-k2d5).</summary>
  private static List<ClarificationAlternative> Alternatives(GrillQuestion q)
  {
    var kept = new List<ClarificationAlternative>();
    foreach (var a in q.Alternatives ?? [])
    {
      var answer = OneLine(a.Answer);
      if (answer.Length == 0 || SameAnswer(answer, q.Recommendation) || kept.Any(k => SameAnswer(k.Answer, answer)))
      {
        continue;
      }

      kept.Add(new ClarificationAlternative { Answer = answer, Consequence = OneLine(a.Consequence) });
      if (kept.Count == MaxAlternatives)
      {
        break;
      }
    }

    return kept;
  }

  /// <summary>The most alternatives a grilling question offers besides its recommendation (ADR-k2d5).</summary>
  public const int MaxAlternatives = 2;

  private static string OneLine(string text) => string.Join(' ', text.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

  /// <summary>Two answers are the same apart from case, spaces and a final full stop.</summary>
  internal static bool SameAnswer(string a, string b) =>
      string.Equals(a.Trim().TrimEnd('.').Trim(), b.Trim().TrimEnd('.').Trim(), StringComparison.OrdinalIgnoreCase);

  private static Clarification Copy(Clarification q) => new()
  {
    Step = q.Step,
    Rule = q.Rule,
    Title = q.Title,
    Question = q.Question,
    Recommendation = q.Recommendation,
    Alternatives = q.Alternatives.Select(a => new ClarificationAlternative { Answer = a.Answer, Consequence = a.Consequence }).ToList(),
    Answer = q.Answer,
  };

  // A number, a separator, then a space: "2:00" or "1.5 °C" are not numbered answers.
  [GeneratedRegex(@"^\s*(?:Q\s*)?(\d+)\s*[.):\-](?:\s+(.*))?$", RegexOptions.IgnoreCase)]
  private static partial Regex NumberedLine();

  /// <summary>
  /// Sends a draft back to the rules step with the developer's reason (REQ-002 AC21, ADR-0049).
  /// The idea, the why and the decisions stay; what follows from the rules is built again.
  /// </summary>
  public static void SendBack(Domain.Refinement refinement, string reason, DateTimeOffset now)
  {
    if (refinement.State != RefinementState.Drafted)
    {
      throw new InvalidOperationException("Only a draft can be sent back");
    }

    var answers = refinement.Answers;
    answers.SentBack.Add(reason.Trim());
    answers.Feedback = [];
    answers.Rules = [];
    answers.RuleIndex = 0;
    answers.Round = [];
    answers.Rounds = 0;
    refinement.State = RefinementState.Grilling;
    refinement.Step = RefinementStep.Rules;
    refinement.Suggestion = "";
    refinement.Spec = "";
    refinement.VisibleScenarios = [];
    refinement.HiddenScenarios = [];
    refinement.SubTasks = [];
    refinement.ScenarioCheck = null;
    refinement.Messages.Add(Message(ChatAuthor.User, $"Sent the draft back: {reason.Trim()}", now));
  }

  /// <summary>Back to the first step with nothing answered (REQ-002 AC12).</summary>
  public static void Restart(Domain.Refinement refinement)
  {
    if (refinement.State == RefinementState.Approved)
    {
      throw new InvalidOperationException("An approved refinement is read-only");
    }

    refinement.State = RefinementState.Grilling;
    refinement.Step = RefinementStep.Idea;
    // The first read of the code stays: starting over may take it again (REQ-002 AC33, ADR-gzq6).
    refinement.Answers = new RefinementAnswers { FirstRead = refinement.Answers.FirstRead };
    refinement.Messages = [];
    refinement.Suggestion = "";
    refinement.Spec = "";
    refinement.VisibleScenarios = [];
    refinement.HiddenScenarios = [];
    refinement.ImpactFiles = [];
    refinement.SubTasks = [];
    refinement.ScenarioCheck = null;
    refinement.Refactoring = false;
  }

  private static RefinementStep Next(Domain.Refinement refinement)
  {
    var answers = refinement.Answers;
    answers.Rounds = 0;
    answers.Feedback = [];
    switch (refinement.Step)
    {
      case RefinementStep.Idea:
        return RefinementStep.Why;
      case RefinementStep.Why:
        return RefinementStep.Rules;
      case RefinementStep.Rules:
        return answers.Rules.Count == 0 ? RefinementStep.Rules : RefinementStep.Examples;
      case RefinementStep.Examples:
        answers.RuleIndex++;
        return answers.RuleIndex < answers.Rules.Count ? RefinementStep.Examples : RefinementStep.Done;
      default:
        return RefinementStep.Done;
    }
  }

  internal static bool IsRepositoryPath(string path) =>
      path.Length > 0
      && !Path.IsPathRooted(path)
      && !path.Contains('\\')
      && !(path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
      && !path.Split('/').Any(part => part is "" or "." or "..")
      && !path.Any(char.IsControl);

  private static IEnumerable<string> Lines(string text) => text.Replace("\r", "").Split('\n').Select(l => l.Trim());

  private static ChatMessage Message(ChatAuthor from, string text, DateTimeOffset at) => new() { From = from, Text = text, At = at };
}
