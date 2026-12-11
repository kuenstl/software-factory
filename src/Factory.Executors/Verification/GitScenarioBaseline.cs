using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>
/// Runs a draft's hidden scenarios on today's code (REQ-002 AC22, ADR-0050): clone the source
/// repository at the commit, as <see cref="GitVerifier"/> does, and run the scenarios without a patch.
/// </summary>
public sealed class GitScenarioBaseline(IScenarioRunner scenarios) : IScenarioBaseline
{
  public async Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, IReadOnlyList<HiddenScenario> hidden, string directory, CancellationToken ct = default)
  {
    var parent = Path.GetDirectoryName(Path.GetFullPath(directory))!;
    Directory.CreateDirectory(parent);
    await ProcessRunner.GitAsync(parent, ct, "clone", "--quiet", "--no-hardlinks", "--", sourceRepository, directory);
    await ProcessRunner.GitAsync(directory, ct, "checkout", "--quiet", "--detach", commit);
    return await scenarios.RunAsync(directory, hidden, ct);
  }
}
