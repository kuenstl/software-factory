using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>What the agent knows when it asks the next question.</summary>
/// <param name="Instructions">The content of <c>factory/refinement/system.md</c>.</param>
/// <param name="Ticket">The ticket; for a new feature (REQ-037) one with an empty key, its summary and description.</param>
/// <param name="RuleName">The rule whose examples are asked for, in the Examples step.</param>
/// <param name="Context">Extra context the developer added (REQ-037); untrusted, like the ticket.</param>
public sealed record RefinementPrompt(
    Ticket Ticket,
    RefinementStep Step,
    RefinementAnswers Answers,
    string? RuleName,
    string Instructions,
    IReadOnlyList<ContextItem>? Context = null)
{
  /// <summary>The context, empty when there is none.</summary>
  public IReadOnlyList<ContextItem> ContextItems => Context ?? [];

  /// <summary>Whether this is a new feature without a Jira ticket yet (REQ-037 AC7).</summary>
  public bool NewFeature => Ticket.Key.Length == 0;
}

/// <summary>One turn of the agent: the question for the step and a proposed answer.</summary>
public sealed record AgentTurn(string Question, string Suggestion);

/// <summary>
/// Extension point: the refinement agent (REQ-002). It fills each step of the
/// conversation with a question and a proposal, and may read the repository
/// (read-only) for the impact analysis. Implementations: the demo agent with
/// canned proposals, and the Copilot agent.
/// </summary>
public interface IRefinementAgent
{
  Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default);
}
