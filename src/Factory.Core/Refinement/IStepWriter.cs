using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>What the step writer gets (REQ-qj87 AC1, ADR-phw6).</summary>
/// <param name="Instructions">The content of <c>factory/refinement/steps.md</c>.</param>
/// <param name="Repository">The source mirror's folder at the commit the scenarios are checked on; read-only.</param>
/// <param name="Hidden">The hidden feature files; untrusted text from the refinement, passed as delimited data (QUAL-004).</param>
/// <param name="Visible">The visible feature files; the same phrases often recur there.</param>
/// <param name="Layout">Where the steps and the test project go.</param>
/// <param name="Repair">The writer's previous file and why it did not build on today's code, when the check asks it to
/// repair that file (REQ-qj87 AC15); <c>null</c> for a first attempt.</param>
public sealed record StepPrompt(
  string Instructions,
  string Repository,
  IReadOnlyList<FeatureFile> Hidden,
  IReadOnlyList<FeatureFile> Visible,
  AcceptanceLayout Layout,
  IProgress<string>? Activity = null,
  StepRepair? Repair = null);

/// <summary>
/// Steps that did not build on today's code for a reason other than the code seam (REQ-qj87 AC15), or that left hidden
/// steps without a step definition (AC18).
/// </summary>
/// <param name="PreviousSteps">The file the writer wrote last time; empty when it wrote none.</param>
/// <param name="BuildErrors">The compiler's errors, one per line; text from a build, passed as delimited data. Empty for unbound steps.</param>
/// <param name="PreviousSeam">The seam the writer named last time.</param>
/// <param name="UnboundSteps">The hidden steps no step definition matches, neither the repository's nor the writer's.</param>
public sealed record StepRepair(string PreviousSteps, string BuildErrors, IReadOnlyList<string> PreviousSeam, IReadOnlyList<string>? UnboundSteps = null);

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
