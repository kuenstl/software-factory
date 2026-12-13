using Factory.Core.Domain;

namespace Factory.Core.Bundles;

/// <summary>
/// What a bundle is built from (REQ-011). Deliberately no
/// <see cref="Refinement"/>: the builder never sees the hidden scenarios.
/// The plan is the Markdown of an approved <see cref="ImplementationPlan"/>, which holds none;
/// <see cref="Features"/> are the visible feature files only.
/// </summary>
/// <param name="Spec">The approved spec (Markdown).</param>
/// <param name="ImpactFiles">Repository-relative paths from the impact analysis.</param>
/// <param name="PromptVersion">A template version of the run type, or <c>null</c> for its default.</param>
/// <param name="Plan">The approved plan as Markdown (REQ-034 AC9); empty for a run without one.</param>
/// <param name="RunHistory">The <c>{{runHistory}}</c> of a factory retrospective (REQ-029); empty for other runs.</param>
/// <param name="Features">The visible feature files of the approved refinement (REQ-038), written to <c>features/</c>; never a hidden one.</param>
/// <param name="Fix">What a review fix run gets on top (REQ-nj7d); <c>null</c> for every other run.</param>
/// <param name="AcceptanceFiles">The paths the factory writes and the patch guard protects as grading the run (REQ-qj87
/// AC9): files, or folders ending in <c>/</c>; the <c>{{acceptanceFiles}}</c> placeholder (REQ-nj7d AC11).</param>
public sealed record BundleRequest(
  int RunId,
  Ticket Ticket,
  string Spec,
  IReadOnlyList<string> ImpactFiles,
  string RunType,
  string? PromptVersion = null,
  string RunHistory = "",
  string Plan = "",
  IReadOnlyList<FeatureFile>? Features = null,
  ReviewFixInput? Fix = null,
  IReadOnlyList<string>? AcceptanceFiles = null);

/// <summary>The pull request a review fix run changes and the accepted findings it addresses (REQ-nj7d AC3).</summary>
/// <param name="PullRequestId">The pull request.</param>
/// <param name="Diff">The pull request's diff against its base.</param>
/// <param name="Findings">The findings as Markdown, one bullet each.</param>
public sealed record ReviewFixInput(int PullRequestId, string Diff, string Findings);
