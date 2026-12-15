namespace Factory.Core.Bundles;

/// <summary>
/// The single input an executor receives: a folder per run (and a zip of
/// it). It never contains hidden acceptance scenarios and never contains
/// tokens (QUAL-001, QUAL-002). Built by <see cref="BundleBuilder"/>, checked by
/// <see cref="BundleValidator"/>, stored and replayed by <see cref="BundleStore"/> (REQ-011).
/// </summary>
/// <param name="Directory">The bundle folder on disk.</param>
/// <param name="Task">Content of <c>task.md</c>: ticket summary, description, acceptance criteria.</param>
/// <param name="Spec">Content of <c>spec.md</c>: the approved spec.</param>
/// <param name="Prompt">Content of <c>prompt.md</c>: the rendered prompt template.</param>
/// <param name="ImpactFiles">Lines of <c>impact-files.txt</c>.</param>
/// <param name="Manifest">Content of <c>run.json</c>.</param>
/// <param name="Plan">Content of <c>plan.md</c>: the approved plan (REQ-034); empty for a run without one.</param>
public sealed record ContextBundle(
  string Directory,
  string Task,
  string Spec,
  string Prompt,
  IReadOnlyList<string> ImpactFiles,
  RunManifest Manifest,
  string Plan = "");

/// <summary>The <c>run.json</c> of a bundle.</summary>
/// <param name="FactoryConfigVersion">The commit of <c>factory/</c> the bundle was built from (REQ-010 AC2).</param>
/// <param name="Model">The run type's model id; <c>null</c> leaves the choice to the executor's settings (REQ-014 AC15).</param>
/// <param name="ReportOnly">
/// The run type runs at autonomy <c>report</c> (REQ-024 AC2): the run report is the result, so the agent may
/// write it even where the run type denies <c>write</c>, and a run without a patch succeeds.
/// </param>
/// <param name="FixesPullRequest">The pull request a review fix run changes (REQ-nj7d); <c>null</c> for every other run.</param>
/// <param name="CriticRound">The critic round before the pull request this bundle is for (REQ-mj26 AC4), from 1; <c>null</c> for a run's own bundle.</param>
public sealed record RunManifest(
  int RunId,
  string TicketKey,
  string RunType,
  string PromptVersion,
  IReadOnlyList<string> AllowedTools,
  IReadOnlyList<string> DeniedTools,
  IReadOnlyList<string> ProtectedPaths,
  string TestCommand,
  RunBudget Budget,
  string FactoryConfigVersion,
  string? Model = null,
  bool ReportOnly = false,
  int? FixesPullRequest = null,
  int? CriticRound = null);

/// <summary>Limits for one run. <c>null</c> means "no limit of this kind".</summary>
/// <param name="MaxTokens">Input and output tokens; the only spend limit of the Claude runtimes.</param>
/// <param name="MaxAiCredits">GitHub AI Credits the Copilot runtime may spend (ADR-2ksp); 1 AIC is USD 0.01.</param>
/// <param name="MaxToolCalls">The most tool calls the agent may ask for; the next one stops the run (REQ-9p94 AC1).</param>
/// <param name="RepeatsWithoutChange">
/// The run stops when the agent asks for the same command this many times with no file written in between (REQ-9p94 AC2).
/// </param>
public sealed record RunBudget(int? MaxTokens, decimal? MaxAiCredits, TimeSpan Timeout, int? MaxToolCalls = null, int? RepeatsWithoutChange = null);
