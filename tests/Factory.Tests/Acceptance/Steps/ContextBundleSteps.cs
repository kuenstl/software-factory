using System.IO.Compression;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Tests.Support;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of ContextBundle.feature (REQ-011). One instance per scenario.</summary>
[Binding]
public sealed class ContextBundleSteps : IDisposable
{
  private readonly FactoryConfigCopy _config = new();
  private readonly TempDirectory _data = new();
  private readonly BundleStore _store;
  private string _spec = DemoSpecs.Acme101Spec;
  private StoredBundle? _built;
  private ContextBundle? _replayed;
  private Exception? _error;

  public ContextBundleSteps()
  {
    _store = new BundleStore(Path.Combine(_data.Path, "bundles"));
  }

  [Given("the demo ticket ACME-101 with an approved spec and hidden scenarios")]
  public void GivenTheDemoTicket()
  {
    // DemoSpecs holds the ticket, the approved spec and the two hidden feature files.
  }

  [Given("the spec quotes a hidden scenario word for word")]
  public void GivenTheSpecQuotesAHiddenScenario() =>
    _spec += "\n" + DemoSpecs.Acme101HiddenDay[DemoSpecs.Acme101HiddenDay.IndexOf("Scenario:", StringComparison.Ordinal)..];

  [Given("the factory configuration has a problem")]
  public void GivenTheConfigurationHasAProblem() => _config.Replace("risk-zones.yaml", "tier: high", "tier: critical");

  [Given("the orchestrator built the bundle of run {int} with implement-ticket v2")]
  [When("the orchestrator builds the bundle of run {int} with implement-ticket v2")]
  public async Task WhenTheOrchestratorBuildsTheBundle(int runId)
  {
    try
    {
      var config = (await _config.LoadAsync()).RequireValid();
      _built = _store.Create(DemoSpecs.Acme101Request(runId, "v2", _spec), config, DemoSpecs.Acme101HiddenScenarios);
    }
    catch (Exception e) when (e is InvalidBundleException or InvalidFactoryConfigException)
    {
      _error = e;
    }
  }

  [Then(@"^the bundle holds task\.md, spec\.md, prompt\.md, impact-files\.txt, run\.json and skills/$")]
  public void ThenTheBundleHoldsItsFiles()
  {
    var entries = Directory.EnumerateFileSystemEntries(_built!.Bundle.Directory).Select(Path.GetFileName).Order();
    Assert.Equal(["impact-files.txt", "prompt.md", "run.json", "skills", "spec.md", "task.md"], entries);
  }

  [Then(@"^run\.json names run (\d+), ticket (\S+), run type (\S+), prompt version (\S+) and the factory/ commit$")]
  public void ThenRunJsonNamesTheRun(int runId, string ticket, string runType, string version)
  {
    using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(_built!.Bundle.Directory, "run.json")));
    var root = json.RootElement;
    Assert.Equal(
      (runId, ticket, runType, version, FixedVersion.Commit),
      (root.GetProperty("runId").GetInt32(), root.GetProperty("ticketKey").GetString(), root.GetProperty("runType").GetString(), root.GetProperty("promptVersion").GetString(), root.GetProperty("factoryConfigVersion").GetString()));
  }

  [Then("the bundle passes validation")]
  public void ThenTheBundlePassesValidation() =>
    Assert.Empty(BundleValidator.Validate(_built!.Bundle.Directory, _built.Bundle.Manifest, DemoSpecs.Acme101HiddenScenarios));

  [Then("no file in the bundle or its zip contains a hidden scenario")]
  public void ThenNoFileContainsAHiddenScenario()
  {
    using var zip = ZipFile.OpenRead(_built!.ZipPath);
    var texts = Directory.EnumerateFiles(_built.Bundle.Directory, "*", SearchOption.AllDirectories).Select(File.ReadAllText)
      .Concat(zip.Entries.Where(e => e.Length > 0).Select(e => new StreamReader(e.Open()).ReadToEnd()))
      .ToList();
    foreach (var step in new[] { "When the time is 22:00", "When the time is 05:59", "When the time is 06:00" })
    {
      Assert.All(texts, text => Assert.DoesNotContain(step, text));
    }
  }

  [Then("building is refused because the bundle contains a hidden scenario")]
  public void ThenBuildingIsRefusedForTheLeak() =>
    Assert.Contains(Assert.IsType<InvalidBundleException>(_error).Problems, p => p.Contains("contains a hidden scenario"));

  [Then("no bundle is stored for run {int}")]
  public void ThenNoBundleIsStored(int runId) =>
    Assert.False(Directory.Exists(_store.FolderOf(runId)) || File.Exists(_store.ZipOf(runId)));

  [Given("someone changes the zip of run {int}")]
  public void GivenSomeoneChangesTheZip(int runId) => File.AppendAllText(_store.ZipOf(runId), "tampered");

  [When("the bundle of run {int} is loaded for replay")]
  public void WhenTheBundleIsLoadedForReplay(int runId)
  {
    try
    {
      _replayed = _store.LoadForReplay(runId);
    }
    catch (InvalidDataException e)
    {
      _error = e;
    }
  }

  [Then("the replayed bundle equals the one built")]
  public void ThenTheReplayedBundleEqualsTheOneBuilt()
  {
    var built = _built!.Bundle;
    Assert.Equal((built.Task, built.Spec, built.Prompt), (_replayed!.Task, _replayed.Spec, _replayed.Prompt));
    Assert.Equal(built.ImpactFiles, _replayed.ImpactFiles);
    Assert.Equal(JsonSerializer.Serialize(built.Manifest), JsonSerializer.Serialize(_replayed.Manifest));
  }

  [Then("loading is refused because the checksum does not match")]
  public void ThenLoadingIsRefused() => Assert.Contains("does not match its checksum", Assert.IsType<InvalidDataException>(_error).Message);

  [Then("building is refused with the configuration problems")]
  public void ThenBuildingIsRefusedWithTheProblems() =>
    Assert.Contains(Assert.IsType<InvalidFactoryConfigException>(_error).Problems, p => p.File == "risk-zones.yaml");

  public void Dispose()
  {
    _config.Dispose();
    _data.Dispose();
  }
}
