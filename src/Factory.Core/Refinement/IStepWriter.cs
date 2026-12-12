using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>What the step writer gets (REQ-qj87 AC1, ADR-phw6).</summary>
/// <param name="Instructions">The content of <c>factory/refinement/steps.md</c>.</param>
/// <param name="Repository">The source mirror's folder at the commit the scenarios are checked on; read-only.</param>
/// <param name="Hidden">The hidden feature files; untrusted text from the refinement, passed as delimited data (QUAL-004).</param>
/// <param name="Visible">The visible feature files; the same phrases often recur there.</param>
/// <param name="Layout">Where the steps and the test project go.</param>
public sealed record StepPrompt(
  string Instructions,
  string Repository,
  IReadOnlyList<FeatureFile> Hidden,
  IReadOnlyList<FeatureFile> Visible,
  AcceptanceLayout Layout,
  IProgress<string>? Activity = null);

/// <summary>What the step writer wrote (REQ-qj87 AC1, AC4).</summary>
/// <param name="Steps">One C# file with a <c>[Binding]</c> class for every hidden step the repository cannot bind yet;
/// empty when it binds them all.</param>
/// <param name="Seam">Signatures of the new code the steps call, e.g. <c>Thermostat.Boost(TimeOnly at)</c>.</param>
/// <param name="Unwritten">Steps it could not write a definition for, and why.</param>
/// <param name="ProductProject">Repository-relative path of the product's <c>.csproj</c> the steps call; needed when the
/// factory generates the test project.</param>
/// <param name="TargetFramework">The product's target framework, e.g. <c>net10.0</c>, when its project file does not say.</param>
public sealed record StepProposal(
  string Steps,
  IReadOnlyList<string> Seam,
  IReadOnlyList<UnwrittenStep> Unwritten,
  string? ProductProject = null,
  string? TargetFramework = null)
{
  /// <summary>Every step is bound already: nothing to write.</summary>
  public static readonly StepProposal None = new("", [], []);
}

/// <summary>
/// Extension point: writes the step definitions a draft's hidden scenarios still need (REQ-qj87, ADR-phw6). It reads
/// the repository (read-only), reuses its steps, calls existing code where it can and names the smallest new code it
/// needs as the code seam. It never writes, pushes or reaches the network. Implementations: the demo writer and the
/// Copilot writer.
/// </summary>
public interface IStepWriter
{
  Task<StepProposal> WriteAsync(StepPrompt prompt, CancellationToken ct = default);
}
