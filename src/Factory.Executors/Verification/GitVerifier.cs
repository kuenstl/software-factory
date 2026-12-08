using Factory.Core.Execution;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>
/// Verifies a patch on a clean checkout (REQ-013): clone the source repository at
/// the base commit, <c>git apply</c>, run the test command, run the hidden scenarios.
/// With <see cref="VerificationRequest.FailToPass"/> the hidden scenarios run on the
/// unpatched checkout first (REQ-027): a bug fix must turn at least one of them from red to green.
/// </summary>
public sealed class GitVerifier(IScenarioRunner scenarios, IMutationTester mutation, TimeSpan testTimeout) : IVerifier
{
  public async Task<VerificationResult> VerifyAsync(VerificationRequest request, CancellationToken ct = default)
  {
    var notRun = new TestResults(request.TestCommand, 0, 0, 0, "Not run");
    var parent = Path.GetDirectoryName(Path.GetFullPath(request.Directory))!;
    Directory.CreateDirectory(parent);
    await ProcessRunner.GitAsync(parent, ct, "clone", "--quiet", "--no-hardlinks", "--", request.SourceRepository, request.Directory);
    await ProcessRunner.GitAsync(request.Directory, ct, "checkout", "--quiet", "--detach", request.BaseCommit);

    IReadOnlyList<ScenarioOutcome>? before = null;
    if (request.FailToPass)
    {
      before = await scenarios.RunAsync(request.Directory, request.HiddenScenarios, ct);
      // The scenario runner may leave generated files behind; the patch must apply to the base commit as it was.
      await ProcessRunner.GitAsync(request.Directory, ct, "clean", "-fdxq");
      await ProcessRunner.GitAsync(request.Directory, ct, "checkout", "--quiet", "--", ".");
    }

    var patchFile = request.Directory.TrimEnd(Path.DirectorySeparatorChar) + ".patch";
    await File.WriteAllTextAsync(patchFile, request.Patch, ct);
    var apply = await ProcessRunner.RunGitAsync(request.Directory, ["apply", "--whitespace=nowarn", patchFile], TimeSpan.FromMinutes(2), ct);
    if (apply.ExitCode != 0)
    {
      return new VerificationResult(false, notRun with { Output = "git apply: " + apply.Output.Trim() }, [], NoMutationTesting.NotRun, before);
    }

    var tests = await TestCommand.RunAsync(request.Directory, request.TestCommand, testTimeout, ct);
    var outcomes = await scenarios.RunAsync(request.Directory, request.HiddenScenarios, ct);
    var mutationSummary = await mutation.RunAsync(request.Directory, request.Patch, ct);
    return new VerificationResult(true, tests, outcomes, mutationSummary, before);
  }
}
