using Factory.Core.Execution;
using Factory.Core.Guard;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>
/// Verifies a patch on a clean checkout (REQ-013): clone the source repository at
/// the base commit, <c>git apply</c>, run the test command, run the hidden scenarios.
/// With <see cref="VerificationRequest.FailToPass"/> the hidden scenarios run on the
/// unpatched checkout first (REQ-027): a bug fix must turn at least one of them from red to green.
/// With <see cref="VerificationRequest.PassToPass"/> they run there too, and so does the test command with only
/// the patch's test files applied (REQ-022, ADR-yg8h): a refactoring's tests must hold on the old code.
/// With <see cref="VerificationRequest.Mutation"/> the changed source files are mutation-tested last (REQ-bgg8).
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
    if (request.FailToPass || request.PassToPass)
    {
      before = await scenarios.RunAsync(request.Directory, request.HiddenScenarios, ct);
      // The scenario runner may leave generated files behind; the patch must apply to the base commit as it was.
      await CleanAsync(request.Directory, ct);
    }

    var patchFile = request.Directory.TrimEnd(Path.DirectorySeparatorChar) + ".patch";
    await File.WriteAllTextAsync(patchFile, request.Patch, ct);
    TestResults? baseTests = null;
    if (request.PassToPass && UnifiedDiff.TestFiles(request.Patch) is { Count: > 0 } testFiles)
    {
      baseTests = await TestFilesOnBaseAsync(request, patchFile, testFiles, ct);
      await CleanAsync(request.Directory, ct);
    }

    var apply = await ProcessRunner.RunGitAsync(request.Directory, ["apply", "--whitespace=nowarn", patchFile], TimeSpan.FromMinutes(2), ct);
    if (apply.ExitCode != 0)
    {
      return new VerificationResult(false, notRun with { Output = "git apply: " + apply.Output.Trim() }, [], MutationResult.NotRun("the patch did not apply"), before, baseTests);
    }

    var tests = await TestCommand.RunAsync(request.Directory, request.TestCommand, testTimeout, ct);
    var outcomes = await scenarios.RunAsync(request.Directory, request.HiddenScenarios, ct);
    // Mutation testing last: it builds and tests the checkout again for every mutant (REQ-bgg8, ADR-9x4h).
    // Stryker needs green tests to start from, so failing tests leave nothing to mutation-test.
    var mutants = request.Mutation is not { } settings ? MutationResult.NotRun("the run type does not ask for it")
      : tests.Failed > 0 ? MutationResult.NotRun("the tests failed")
      : await mutation.RunAsync(request.Directory, request.Patch, settings, ct);
    return new VerificationResult(true, tests, outcomes, mutants, before, baseTests);
  }

  // Only the test files of the patch on the old code (REQ-022 AC10): git apply --include takes a pattern per path.
  private async Task<TestResults> TestFilesOnBaseAsync(VerificationRequest request, string patchFile, IReadOnlyList<string> testFiles, CancellationToken ct)
  {
    var arguments = new List<string> { "apply", "--whitespace=nowarn" };
    arguments.AddRange(testFiles.Select(f => "--include=" + Pattern(f)));
    arguments.Add(patchFile);
    var apply = await ProcessRunner.RunGitAsync(request.Directory, arguments, TimeSpan.FromMinutes(2), ct);
    if (apply.ExitCode != 0)
    {
      return new TestResults(request.TestCommand, 0, 1, 0, "git apply of the test files: " + apply.Output.Trim());
    }

    return await TestCommand.RunAsync(request.Directory, request.TestCommand, testTimeout, ct);
  }

  /// <summary>A path as a literal <c>--include</c> pattern: git matches it with wildcards, so they are escaped.</summary>
  internal static string Pattern(string path)
  {
    var text = new System.Text.StringBuilder(path.Length);
    foreach (var c in path)
    {
      if (c is '*' or '?' or '[' or ']' or '\\')
      {
        text.Append('\\');
      }

      text.Append(c);
    }

    return text.ToString();
  }

  private static async Task CleanAsync(string directory, CancellationToken ct)
  {
    await ProcessRunner.GitAsync(directory, ct, "clean", "-fdxq");
    await ProcessRunner.GitAsync(directory, ct, "checkout", "--quiet", "--", ".");
  }
}
