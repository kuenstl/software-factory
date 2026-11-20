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
public static class RefinementConversation
{
  /// <summary>Records <paramref name="answer"/> for the current step and moves on, or refuses it.</summary>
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
    switch (refinement.Step)
    {
      case RefinementStep.Idea:
        answers.Idea = text;
        break;
      case RefinementStep.Why:
        answers.Why = text;
        break;
      case RefinementStep.Rules:
        var names = Lines(text).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();
        answers.Rules = names.Select(n => new RuleAnswer { Name = n }).ToList();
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

  /// <summary>Records the agent's question and proposal for the current step.</summary>
  public static void Ask(Domain.Refinement refinement, AgentTurn turn, DateTimeOffset now)
  {
    refinement.Messages.Add(Message(ChatAuthor.Agent, turn.Question, now));
    refinement.Suggestion = turn.Suggestion;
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
    refinement.HiddenScenarios = [];
    refinement.ImpactFiles = [];
    refinement.SubTasks = [];
  }

  private static RefinementStep Next(Domain.Refinement refinement)
  {
    var answers = refinement.Answers;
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
        return answers.RuleIndex < answers.Rules.Count ? RefinementStep.Examples : RefinementStep.Plan;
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
