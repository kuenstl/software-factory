using System.IO.Compression;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Tests.Support;

namespace Factory.Tests.Bundles;

/// <summary>REQ-011, QUAL-002: building, validating, storing and replaying bundles. One store per test.</summary>
public sealed class BundleStoreTests : IAsyncLifetime
{
  private readonly FactoryConfigCopy _config = new();
  private readonly TempDirectory _data = new();
  private BundleStore _store = null!;
  private FactoryConfig _factory = null!;

  public async Task InitializeAsync()
  {
    _store = new BundleStore(Path.Combine(_data.Path, "bundles"));
    _factory = (await _config.LoadAsync()).RequireValid();
  }

  public Task DisposeAsync()
  {
    _config.Dispose();
    _data.Dispose();
    return Task.CompletedTask;
  }

  private StoredBundle Build(int runId = 7, string? version = "v2", string spec = DemoSpecs.Acme101Spec) =>
    _store.Create(DemoSpecs.Acme101Request(runId, version, spec), _factory, DemoSpecs.Acme101HiddenScenarios);

  [Fact]
  public void Create_WhenRequestIsValid_ShouldWriteEveryBundleFile()
  {
    var stored = Build();

    var files = Directory.EnumerateFileSystemEntries(stored.Bundle.Directory).Select(Path.GetFileName).Order();
    Assert.Equal(["impact-files.txt", "plan.md", "prompt.md", "run.json", "skills", "spec.md", "task.md"], files);
  }

  [Fact]
  public void Create_WhenRequestIsValid_ShouldWriteRunJsonForTheRun()
  {
    var stored = Build();

    using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(stored.Bundle.Directory, "run.json")));
    var root = json.RootElement;
    Assert.Equal(
      (7, "ACME-101", "implement-ticket", "v2", "dotnet test", FixedVersion.Commit),
      (root.GetProperty("runId").GetInt32(), root.GetProperty("ticketKey").GetString(), root.GetProperty("runType").GetString(), root.GetProperty("promptVersion").GetString(), root.GetProperty("testCommand").GetString(), root.GetProperty("factoryConfigVersion").GetString()));
  }

  [Fact]
  public void Create_WhenRequestIsValid_ShouldCarryToolsProtectedPathsAndBudget()
  {
    var manifest = Build().Bundle.Manifest;

    Assert.Contains("shell(git push)", manifest.DeniedTools);
    Assert.Contains("factory/", manifest.ProtectedPaths);
    Assert.Equal(TimeSpan.FromMinutes(45), manifest.Budget.Timeout);
  }

  [Fact]
  public void Create_WhenNoPromptVersionIsGiven_ShouldUseTheRunTypesDefault()
  {
    Assert.Equal("v3", Build(version: null).Bundle.Manifest.PromptVersion);
  }

  [Fact]
  public void Create_WhenRunTypeHasSkills_ShouldCopyThemIntoSkills()
  {
    var stored = Build();

    Assert.Equal(_config.Read("skills/csharp-conventions.md"), File.ReadAllText(Path.Combine(stored.Bundle.Directory, "skills", "csharp-conventions.md")));
  }

  [Fact]
  public void Create_WhenRendered_ShouldLeaveNoPlaceholderInThePrompt()
  {
    Assert.DoesNotContain("{{", Build().Bundle.Prompt);
  }

  [Fact]
  public void Create_WhenRendered_ShouldPutTheDefinitionOfDoneWithTheTestCommandFirst()
  {
    Assert.Contains("## Definition of done\n\n- `dotnet test` passes.\n- Every acceptance criterion", Build().Bundle.Prompt);
  }

  [Fact]
  public void Create_WhenTicketHasAcceptanceCriteria_ShouldPutThemIntoTaskAsUntrustedData()
  {
    var task = Build().Bundle.Task;

    Assert.Contains("<untrusted-data source=\"ticket.acceptanceCriteria\">\n- Between 22:00 and 06:00", task);
  }

  [Fact]
  public void Create_WhenStored_ShouldWriteAZipAndItsChecksum()
  {
    var stored = Build();

    Assert.Equal(stored.Sha256 + "\n", File.ReadAllText(stored.ZipPath + ".sha256"));
    using var zip = ZipFile.OpenRead(stored.ZipPath);
    Assert.Contains(zip.Entries, e => e.FullName == "run.json");
  }

  [Fact]
  public void Create_WhenStored_ShouldContainNoHiddenScenarioInFolderOrZip()
  {
    var stored = Build();

    using var zip = ZipFile.OpenRead(stored.ZipPath);
    var texts = Directory.EnumerateFiles(stored.Bundle.Directory, "*", SearchOption.AllDirectories).Select(File.ReadAllText)
      .Concat(zip.Entries.Where(e => e.Length > 0).Select(e => new StreamReader(e.Open()).ReadToEnd()));
    Assert.All(texts, text => Assert.DoesNotContain("When the time is 05:59", text));
  }

  [Fact]
  public void Create_WhenSpecQuotesAHiddenScenario_ShouldRefuseAndStoreNothing()
  {
    var leaking = DemoSpecs.Acme101Spec + "\n  Scenario:   Just before the night ends\n Given a thermostat with a target of 21 °C\n When the time is 05:59\n    Then the effective target is 18 °C\n";

    var error = Assert.Throws<InvalidBundleException>(() => Build(spec: leaking));

    Assert.Equal((true, false, false), (error.Problems.Any(p => p.Contains("contains a hidden scenario")), Directory.Exists(_store.FolderOf(7)), File.Exists(_store.ZipOf(7))));
  }

  [Fact]
  public void Create_WhenRunAlreadyHasABundle_ShouldRefuseToRebuildIt()
  {
    Build();

    Assert.Throws<InvalidOperationException>(() => Build());
  }

  [Theory]
  [InlineData("../secrets.txt")]
  [InlineData("/etc/passwd")]
  [InlineData("src\\A.cs")]
  [InlineData("")]
  public void Create_WhenAnImpactFileIsNotARepositoryPath_ShouldRefuse(string path)
  {
    var request = DemoSpecs.Acme101Request(7) with { ImpactFiles = [path] };

    Assert.Throws<ArgumentException>(() => _store.Create(request, _factory, []));
  }

  [Fact]
  public void Create_WhenPromptVersionDoesNotExist_ShouldRefuse()
  {
    Assert.Throws<ArgumentException>(() => Build(version: "v9"));
  }

  [Fact]
  public void LoadForReplay_WhenBundleIsUnchanged_ShouldReturnTheSameBundle()
  {
    var built = Build().Bundle;

    var replayed = _store.LoadForReplay(7);

    Assert.Equal((built.Task, built.Spec, built.Prompt), (replayed.Task, replayed.Spec, replayed.Prompt));
    Assert.Equal(built.ImpactFiles, replayed.ImpactFiles);
    Assert.Equal(JsonSerializer.Serialize(built.Manifest), JsonSerializer.Serialize(replayed.Manifest));
  }

  [Fact]
  public void LoadForReplay_WhenZipWasChanged_ShouldRefuse()
  {
    var stored = Build();
    File.AppendAllText(stored.ZipPath, "x");

    Assert.Throws<InvalidDataException>(() => _store.LoadForReplay(7));
  }

  [Fact]
  public void LoadForReplay_WhenRunHasNoBundle_ShouldThrowKeyNotFound()
  {
    Assert.Throws<KeyNotFoundException>(() => _store.LoadForReplay(99));
  }
}

/// <summary>REQ-011 AC5: the validator on its own.</summary>
public sealed class BundleValidatorTests : IDisposable
{
  private readonly TempDirectory _temp = new();

  public void Dispose() => _temp.Dispose();

  [Fact]
  public void Validate_WhenFilesAreMissing_ShouldNameEach()
  {
    File.WriteAllText(Path.Combine(_temp.Path, "task.md"), "");

    var problems = BundleValidator.Validate(_temp.Path, TestBundles.For("ACME-101").Manifest, []);

    Assert.Equal(["spec.md is missing", "prompt.md is missing", "impact-files.txt is missing", "run.json is missing", "skills/ is missing"], problems);
  }

  [Fact]
  public async Task Validate_WhenAFeatureFileIsPresent_ShouldReportIt()
  {
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();
    var bundle = BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1), factory);
    File.WriteAllText(Path.Combine(bundle.Directory, "skills", "extra.FEATURE"), "Feature: x");

    var problems = BundleValidator.Validate(bundle.Directory, bundle.Manifest, []);

    Assert.Equal([$"skills{Path.DirectorySeparatorChar}extra.FEATURE is a .feature file outside features/; hidden scenarios never go into a bundle"], problems);
  }

  [Fact]
  public async Task Write_WhenVisibleFeatureFilesAreGiven_ShouldPutThemIntoFeaturesAndStayValid()
  {
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();
    var visible = new FeatureFile { FileName = "acme-101-night.feature", Content = "@ACME-101\nFeature: Night\n\n  Scenario: 23:00\n    Given 20 °C\n    When it is 23:00\n    Then 17 °C\n" };

    var bundle = BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1) with { Features = [visible] }, factory);

    Assert.Equal(visible.Content, File.ReadAllText(Path.Combine(bundle.Directory, "features", "acme-101-night.feature")));
    Assert.Empty(BundleValidator.Validate(bundle.Directory, bundle.Manifest, DemoSpecs.Acme101HiddenScenarios));
  }

  [Fact]
  public async Task Validate_WhenAFeatureFileInFeaturesHoldsAHiddenScenario_ShouldReportIt()
  {
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();
    var leaked = new FeatureFile { FileName = "acme-101-night.feature", Content = DemoSpecs.Acme101HiddenDay };

    var bundle = BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1) with { Features = [leaked] }, factory);

    Assert.Equal([$"features{Path.DirectorySeparatorChar}acme-101-night.feature contains a hidden scenario"], BundleValidator.Validate(bundle.Directory, bundle.Manifest, DemoSpecs.Acme101HiddenScenarios));
  }

  [Theory]
  [InlineData("ACME-101")]
  [InlineData("flow-42")]
  [InlineData("software-factory-7")]
  public async Task Write_WhenTheKeyIsAJiraOrGitHubTicketKey_ShouldWriteTheBundle(string key)
  {
    // REQ-039: GitHub issues are tickets named after the board or repository.
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();
    var ticket = DemoSpecs.TicketOf("ACME-101");
    ticket.Key = key;

    var bundle = BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1) with { Ticket = ticket }, factory);

    Assert.Equal(key, bundle.Manifest.TicketKey);
  }

  [Theory]
  [InlineData("../x-1")]
  [InlineData("flow-")]
  [InlineData("flow 42")]
  [InlineData("-1")]
  [InlineData("flow-0")]
  [InlineData("flow--1")]
  public async Task Write_WhenTheKeyIsNoTicketKey_ShouldThrow(string key)
  {
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();
    var ticket = DemoSpecs.TicketOf("ACME-101");
    ticket.Key = key;

    Assert.Throws<ArgumentException>(() => BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1) with { Ticket = ticket }, factory));
  }

  [Theory]
  [InlineData("../escape.feature")]
  [InlineData("sub/night.feature")]
  [InlineData("night.md")]
  public async Task Write_WhenAFeatureFileNameIsNotPlain_ShouldThrow(string name)
  {
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();

    Assert.Throws<ArgumentException>(() => BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1) with { Features = [new FeatureFile { FileName = name }] }, factory));
  }

  [Fact]
  public async Task Validate_WhenRunJsonIsForAnotherRun_ShouldReportIt()
  {
    using var config = new FactoryConfigCopy();
    var factory = (await config.LoadAsync()).RequireValid();
    var bundle = BundleBuilder.Write(Path.Combine(_temp.Path, "b"), DemoSpecs.Acme101Request(1), factory);

    var problems = BundleValidator.Validate(bundle.Directory, bundle.Manifest with { RunId = 2 }, []);

    Assert.Single(problems);
  }
}
