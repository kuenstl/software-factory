using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>What the agent knows when it asks the next question.</summary>
/// <param name="Instructions">The content of <c>factory/refinement/system.md</c>.</param>
/// <param name="Ticket">The ticket; for a new feature (REQ-037) one with an empty key, its summary and description.</param>
/// <param name="RuleName">The rule whose examples are asked for, in the Examples step.</param>
/// <param name="Context">Extra context the developer added (REQ-037); untrusted, like the ticket.</param>
/// <param name="MayGrill">Whether the agent may ask a round of follow-up questions now (REQ-002 AC16, AC18, AC19).</param>
/// <param name="NameFeature">
/// Whether the agent names the new feature from the accepted idea in <see cref="AgentTurn.Name"/> (REQ-037 AC14, ADR-0058).
/// </param>
/// <param name="Activity">
/// Where the agent reports each tool use in a few words ("Reading src/Thermostat.cs"), for the chat to show while it
/// waits (REQ-002 AC29, ADR-0082); <c>null</c> when nobody follows the turn.
/// </param>
public sealed record RefinementPrompt(
    Ticket Ticket,
    RefinementStep Step,
    RefinementAnswers Answers,
    string? RuleName,
    string Instructions,
    IReadOnlyList<ContextItem>? Context = null,
    bool MayGrill = false,
    bool NameFeature = false,
    IProgress<string>? Activity = null)
{
  /// <summary>The context, empty when there is none.</summary>
  public IReadOnlyList<ContextItem> ContextItems => Context ?? [];

  /// <summary>Whether this is a new feature without a Jira ticket yet (REQ-037 AC7).</summary>
  public bool NewFeature => Ticket.Key.Length == 0;
}

/// <summary>
/// One grilling question: a short title, the question, the answer the agent recommends and, only where the
/// decision is a real trade-off, up to two other answers with what each leads to (REQ-002 AC16, ADR-k2d5).
/// </summary>
public sealed record GrillQuestion(string Title, string Question, string Recommendation, IReadOnlyList<GrillAlternative>? Alternatives = null);

/// <summary>An answer to a grilling question other than the recommendation, and its consequence in one line (ADR-k2d5).</summary>
public sealed record GrillAlternative(string Answer, string Consequence);

/// <summary>
/// One turn of the agent: either a grilling <paramref name="Round"/> (when it is not empty and
/// grilling is allowed), or the question for the step and a proposed answer.
/// </summary>
/// <param name="Name">The new feature's name, when <see cref="RefinementPrompt.NameFeature"/> asked for it (ADR-0058).</param>
public sealed record AgentTurn(string Question, string Suggestion, IReadOnlyList<GrillQuestion>? Round = null, string? Name = null);

/// <summary>
/// What the agent found in the code before its first question (REQ-002 AC25, ADR-0073): behaviour that is
/// already there and, roughly, what is to change. Behaviour and areas, not files.
/// </summary>
public sealed record CodeResearch(IReadOnlyList<string> Existing, IReadOnlyList<string> Changes)
{
  /// <summary>Nothing found.</summary>
  public static readonly CodeResearch None = new([], []);
}

/// <summary>
/// Extension point: the refinement agent (REQ-002). It fills each step of the
/// conversation with a question and a proposal, may first grill the developer
/// in rounds of numbered questions with recommended answers, and may read the repository
/// (read-only) to look facts up. Implementations: the demo agent with
/// canned proposals, and the Copilot agent.
/// </summary>
public interface IRefinementAgent
{
  Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default);

  /// <summary>
  /// Reads the repository (read-only) before the first question and lists what is already there and
  /// what is to change (REQ-002 AC25, ADR-0073). The default finds nothing.
  /// </summary>
  Task<CodeResearch> ResearchAsync(RefinementPrompt prompt, CancellationToken ct = default) => Task.FromResult(CodeResearch.None);
}
