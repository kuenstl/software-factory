namespace Factory.Core.Bundles;

/// <summary>
/// The single input an executor receives: a folder per run (and a zip of
/// it). It never contains hidden acceptance scenarios and never contains
/// tokens (QUAL-001, QUAL-002). Milestone 3 adds creation, validation,
/// storage and replay; milestone 1 fixes the shape.
/// </summary>
/// <param name="Directory">The bundle folder on disk.</param>
/// <param name="Task">Content of <c>task.md</c>: ticket summary, description, acceptance criteria.</param>
/// <param name="Spec">Content of <c>spec.md</c>: the approved spec.</param>
/// <param name="Prompt">Content of <c>prompt.md</c>: the rendered prompt template.</param>
/// <param name="ImpactFiles">Lines of <c>impact-files.txt</c>.</param>
/// <param name="Manifest">Content of <c>run.json</c>.</param>
public sealed record ContextBundle(
  string Directory,
  string Task,
  string Spec,
  string Prompt,
  IReadOnlyList<string> ImpactFiles,
  RunManifest Manifest);

/// <summary>The <c>run.json</c> of a bundle.</summary>
public sealed record RunManifest(
  int RunId,
  string TicketKey,
  string RunType,
  string PromptVersion,
  IReadOnlyList<string> AllowedTools,
  IReadOnlyList<string> DeniedTools,
  IReadOnlyList<string> ProtectedPaths,
  string TestCommand,
  RunBudget Budget);

/// <summary>Limits for one run. <c>null</c> means "no limit of this kind".</summary>
public sealed record RunBudget(int? MaxTokens, int? MaxPremiumRequests, TimeSpan Timeout);
