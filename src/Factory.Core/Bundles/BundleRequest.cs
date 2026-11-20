using Factory.Core.Domain;

namespace Factory.Core.Bundles;

/// <summary>
/// What a bundle is built from (REQ-011). Deliberately no
/// <see cref="Refinement"/>: the builder never sees the hidden scenarios.
/// </summary>
/// <param name="Spec">The approved spec (Markdown).</param>
/// <param name="ImpactFiles">Repository-relative paths from the impact analysis.</param>
/// <param name="PromptVersion">A template version of the run type, or <c>null</c> for its default.</param>
public sealed record BundleRequest(
  int RunId,
  Ticket Ticket,
  string Spec,
  IReadOnlyList<string> ImpactFiles,
  string RunType,
  string? PromptVersion = null);
