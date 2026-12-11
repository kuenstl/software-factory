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
      case RefinementStep.Rules:
        var lines = Lines(text).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        var notEars = lines.FirstOrDefault(l => EarsRequirement.ParseRuleLine(l) is null);
        if (notEars is not null)
        {
          refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
          refinement.Messages.Add(Message(ChatAuthor.Agent, $"\"{notEars}\" is not an EARS rule yet. {EarsRequirement.Hint}", now));
          return ReplyOutcome.Refused(EarsRequirement.Hint);
        }

        answers.Rules = lines.Select(EarsRequirement.ParseRuleLine)
            .Select(r => new RuleAnswer { Name = r!.Name, Requirement = r.Rule.Sentence })
            .ToList();
        answers.RuleIndex = 0;
        break;
      case RefinementStep.Examples:
        var examples = Lines(text).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        var bad = examples.FirstOrDefault(e => GherkinExamples.ParseExample(e) is null);
        if (bad is not null)
        {
          refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
          refinement.Messages.Add(Message(ChatAuthor.Agent, $"\"{bad}\" is not an example yet. {GherkinExamples.ExampleHint}", now));
          return ReplyOutcome.Refused(GherkinExamples.ExampleHint);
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
  /// (REQ-002 AC16), otherwise the question and proposal for the current step.
  /// </summary>
  public static void Ask(Domain.Refinement refinement, AgentTurn turn, DateTimeOffset now)
  {
    var round = (turn.Round ?? []).Where(q => q.Question.Trim().Length > 0).ToList();
    if (round.Count > 0 && MayGrill(refinement))
    {
      AskRound(refinement, round, now);
      return;
    }

    // A round that is not allowed may come without a question: ask for the step instead of saying nothing.
    var question = turn.Question.Trim().Length > 0 ? turn.Question : StepQuestion(refinement);
    refinement.Messages.Add(Message(ChatAuthor.Agent, question, now));
    refinement.Suggestion = turn.Suggestion;
  }

  private static string StepQuestion(Domain.Refinement refinement) => refinement.Step switch
  {
    RefinementStep.Idea => "What does this ticket change?",
    RefinementStep.Why => "Who benefits from it, and what do they gain?",
    RefinementStep.Rules => "Which rules must hold? One rule per line, as <name>: <EARS sentence>, e.g. \"Night setback: While it is night, the thermostat shall lower the target\".",
    RefinementStep.Examples => $"Give one or more examples for \"{CurrentRule(refinement)}\", one per line, as Given …, when …, then ….",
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

  private static void AskRound(Domain.Refinement refinement, IReadOnlyList<GrillQuestion> round, DateTimeOffset now)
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
    var lines = new List<string> { round.Count == 1 ? $"Before I propose {subject}, one question:" : $"Before I propose {subject}, {round.Count} questions:", "" };
    for (var i = 0; i < answers.Round.Count; i++)
    {
      var q = answers.Round[i];
      lines.Add($"{i + 1}. {q.Title}: {q.Question}");
      if (q.Recommendation.Length > 0)
      {
        lines.Add($"   Recommended: {q.Recommendation}");
      }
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
        copy.Answer = IsYes(reply) && q.Recommendation.Length > 0 ? q.Recommendation : reply;
      }

      return copy;
    });
    answers.Clarifications = [.. answers.Clarifications, .. asked];
    answers.Round = [];
    refinement.Messages.Add(Message(ChatAuthor.User, answer, now));
    return ReplyOutcome.Ok;
  }

  private static bool IsYes(string reply) =>
      reply.Trim().TrimEnd('.', '!').ToLowerInvariant() is "yes" or "y" or "ok" or "okay" or "agreed" or "ja" or "j";

  private static Clarification Copy(Clarification q) => new()
  {
    Step = q.Step,
    Rule = q.Rule,
    Title = q.Title,
    Question = q.Question,
    Recommendation = q.Recommendation,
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
    refinement.Answers = new RefinementAnswers();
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
      && !path.Split('/').Any(part => part is "" or "." or "..")
      && !path.Any(char.IsControl);

  private static IEnumerable<string> Lines(string text) => text.Replace("\r", "").Split('\n').Select(l => l.Trim());

  private static ChatMessage Message(ChatAuthor from, string text, DateTimeOffset at) => new() { From = from, Text = text, At = at };
}
