using Factory.Core.Guard;
using Factory.Tests.Support;
using Reqnroll;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of PatchGuard.feature (REQ-012). One instance per scenario.</summary>
[Binding]
public sealed class PatchGuardSteps : IDisposable
{
  private const string TestFile = "tests/Acme.Thermostat.Tests/ThermostatTests.cs";

  private readonly FactoryConfigCopy _config = new();
  private string _patch = "";
  private GuardResult? _result;

  public void Dispose() => _config.Dispose();

  [Given(@"^a patch that changes factory/run-types\.yaml without git headers$")]
  public void GivenAPlainDiff() => _patch = "--- a/factory/run-types.yaml\n+++ b/factory/run-types.yaml\n@@ -1 +1 @@\n-old\n+evil\n";

  [Given("a patch that changes a test file as a binary patch")]
  public void GivenABinaryPatch() => _patch = $"diff --git a/{TestFile} b/{TestFile}\nindex 1..2 100644\nGIT binary patch\nliteral 5\nMcmZ?b00000\n\n";

  [Given("a patch that moves a test file out of the tests")]
  public void GivenAMovedTest() => _patch = $"diff --git a/{TestFile} b/docs/old.txt\nsimilarity index 100%\nrename from {TestFile}\nrename to docs/old.txt\n";

  [Given("a patch that creates a symbolic link")]
  public void GivenALink() => _patch = "diff --git a/src/Leak.cs b/src/Leak.cs\nnew file mode 120000\nindex 0000000..1111111\n--- /dev/null\n+++ b/src/Leak.cs\n@@ -0,0 +1 @@\n+/etc/passwd\n";

  [Given("a patch that adds Thread.Sleep to a test")]
  public void GivenAWait() => _patch = Diff(TestFile, ["Thread.Sleep(500);"]);

  [Given(@"^a patch that switches the tests off in (\S+)$")]
  public void GivenATestSwitch(string project) => _patch = Diff(project, ["<IsTestProject>false</IsTestProject>"]);

  [Given(@"^a patch that changes (\S+)$")]
  public void GivenAChange(string path) => _patch = Diff(path, ["// changed"]);

  [Given(@"^a patch that removes an assertion from (\S+)$")]
  public void GivenARemovedAssertion(string path) => _patch = Diff(path, ["var target = 22.0;"], ["Assert.Equal(22.0, target);"]);

  [When(@"^the patch guard checks it for a review fix of a pull request that added (\S+)$")]
  public async Task WhenTheGuardChecksAReviewFix(string added) =>
    _result = PatchGuard.Check(_patch, (await _config.LoadAsync()).RequireValid().RunType("fix-review"), [], new HashSet<string> { added });

  [When("the patch guard checks it for the implement-ticket run type")]
  public async Task WhenTheGuardChecks() =>
    _result = PatchGuard.Check(_patch, (await _config.LoadAsync()).RequireValid().RunType("implement-ticket"));

  [Then("the patch is rejected because it {string}")]
  public void ThenRejected(string reason)
  {
    Assert.True(_result!.Rejected);
    Assert.Contains(_result.Findings, f => f.Severity == GuardSeverity.Reject && f.Reason.Contains(reason, StringComparison.Ordinal));
  }

  [Then("the patch is flagged because it {string}")]
  public void ThenFlagged(string reason) =>
    Assert.Contains(_result!.Findings, f => f.Severity == GuardSeverity.Flag && f.Reason.Contains(reason, StringComparison.Ordinal));

  [Then("the patch is not rejected")]
  public void ThenNotRejected() => Assert.False(_result!.Rejected);

  [Then("the patch guard finds nothing")]
  public void ThenNothing() => Assert.Empty(_result!.Findings);
}
