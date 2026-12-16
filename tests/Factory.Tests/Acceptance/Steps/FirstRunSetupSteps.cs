using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Factory.Web.Hosting.Desktop;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of FirstRunSetup.feature (REQ-017 AC5, REQ-031 AC6, ADR-0054).</summary>
[Binding]
public sealed class FirstRunSetupSteps : IDisposable
{
  private readonly SetupMachine _machine = new();
  private readonly TempDirectory _state = new();
  private SetupReport? _report;
  private (int Exit, string Output, string Error) _save;
  private int _agentToolsStarted;
  private readonly ConcurrentDictionary<string, StrongBox<int>> _asking = new();
  private readonly ConcurrentDictionary<string, ManualResetEventSlim> _secondQuestion = new();
  private bool _askedTwiceAtOnce;
  private WebApplicationFactory<Program>? _app;
  private RepositoryLookupResult? _lookup;
  private string? _gitFinds;
  private string? _gitCannotReach;
  private readonly List<string> _gitAsked = [];

  [Then("the app gives its factory window the function the UI's \"Switch to real mode\" calls")]
  public void ThenTheWindowAndTheUiAgreeOnOpenSetup()
  {
    // A contract between Rust and TypeScript (REQ-017 AC5.6, ADR-0057): neither side's own tests see the other.
    var app = File.ReadAllText(RepositoryRoot.Combine("desktop", "src-tauri", "src", "setup.rs"));
    var lib = File.ReadAllText(RepositoryRoot.Combine("desktop", "src-tauri", "src", "lib.rs"));
    var frame = File.ReadAllText(RepositoryRoot.Combine("desktop", "src-tauri", "src", "frame.rs"));
    var ui = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "lib", "desktop.ts"));
    Assert.Contains("pub const OPEN_SETUP: &str = \"() => window.location.assign('/desktop/setup')\";", app);
    Assert.Contains("pub const SETUP_PATH: &str = \"/desktop/setup\";", app);
    Assert.Contains("window.factoryDesktop = Object.freeze(", frame);
    Assert.Contains("format!(\", openSetup: {open}\")", frame);
    Assert.Contains(".initialization_script(frame::window_script(Some(setup::OPEN_SETUP)))\n        .on_navigation(", lib.ReplaceLineEndings("\n"));
    Assert.Contains("factoryDesktop?: DesktopApp & { window?: DesktopWindow };", ui);
    Assert.Contains("openSetup(): void;", ui);
    Assert.False(Directory.Exists(RepositoryRoot.Combine("ui", "src", "routes", "desktop")), "the UI must have no route at /desktop/setup");
  }

  [Then("the app gives its factory window the controls the UI's title bar calls")]
  public void ThenTheWindowAndTheUiAgreeOnTheWindowControls()
  {
    // A contract between Rust and TypeScript (REQ-017 AC10, ADR-0070): the names the app's script
    // defines are the ones the UI's title bar calls, and every window gets them, a team server's too.
    var frame = File.ReadAllText(RepositoryRoot.Combine("desktop", "src-tauri", "src", "frame.rs"));
    var lib = File.ReadAllText(RepositoryRoot.Combine("desktop", "src-tauri", "src", "lib.rs"));
    var ui = File.ReadAllText(RepositoryRoot.Combine("ui", "src", "lib", "desktop.ts"));
    foreach (var (name, command) in new[] { ("minimize", "minimize"), ("toggleMaximize", "toggle_maximize"), ("isMaximized", "is_maximized"), ("close", "close") })
    {
      Assert.Contains($"{name}: () => call('{command}')", frame);
      Assert.Contains($"{name}(): Promise<", ui);
    }
    Assert.Contains("'minimize', 'toggleMaximize', 'isMaximized', 'close'", ui);
    Assert.Contains(".decorations(false);", lib);
    Assert.Contains("return builder.initialization_script(frame::window_script(None));", lib);
    Assert.Contains("app.add_capability(frame::capability(WINDOW, server.as_deref()))?;", lib);
  }

  [Given("git finds a repository at {string}")]
  public void GivenGitFindsARepositoryAt(string cloneUrl)
  {
    _gitFinds = cloneUrl;
    _machine.Lookup = new RepositoryLookup(AskGit);
  }

  [Given("git cannot reach {string}")]
  public void GivenGitCannotReach(string host)
  {
    _gitCannotReach = host;
    _machine.Lookup = new RepositoryLookup(AskGit);
  }

  // A stand-in for git ls-remote with the messages git 2.43 writes over https (ADR-nqp9).
  private Task<GitAnswer> AskGit(string cloneUrl, CancellationToken ct)
  {
    _gitAsked.Add(cloneUrl);
    var host = new Uri(cloneUrl).Host;
    return Task.FromResult(
      host == _gitCannotReach ? new GitAnswer(128, $"fatal: unable to access '{cloneUrl}/': Could not resolve host: {host}\n")
      : cloneUrl == _gitFinds ? new GitAnswer(0, "")
      : new GitAnswer(128, $"remote: Repository not found.\nfatal: repository '{cloneUrl}/' not found\n"));
  }

  [When("the wizard looks up {string}")]
  public async Task WhenTheWizardLooksUp(string address)
  {
    var (exit, output, error) = await _machine.SetupAsync(address + "\n", "reach");
    Assert.True(exit == 0, error);
    _lookup = JsonSerializer.Deserialize<RepositoryLookupResult>(output, SetupCommand.Json);
  }

  [Then("the lookup answers {string}")]
  public void ThenTheLookupAnswers(string answer) => Assert.Equal(answer, _lookup!.Answer);

  [Then("the lookup answers {string} naming {string}")]
  public void ThenTheLookupAnswersNaming(string answer, string named)
  {
    Assert.Equal(answer, _lookup!.Answer);
    Assert.Contains(named, _lookup.Detail);
  }

  [Then("git was not asked")]
  public void ThenGitWasNotAsked() => Assert.Empty(_gitAsked);

  [Given("a desktop backend's data folder where nothing is set up")]
  public void GivenAFreshDataFolder() => Assert.Empty(_machine.Entries());

  [Given("the Copilot CLI and a signed-in Claude CLI are installed")]
  public void GivenBothCliToolsAreInstalled() => _machine.Detection = FakeAgents(claudeSignedIn: true);

  [Given("the Claude CLI is installed but not signed in")]
  public void GivenTheClaudeCliIsNotSignedIn() => _machine.Detection = FakeAgents(claudeSignedIn: false);

  // Each question waits a moment for a second one to the same tool: asked side by side, the second
  // would come within that moment (REQ-017 AC5.3: the Claude CLI's starts may each write ~/.claude.json).
  private AgentDetection FakeAgents(bool claudeSignedIn) => new(
    command => "/tools/" + command,
    (tool, args) =>
    {
      Interlocked.Increment(ref _agentToolsStarted);
      var asking = _asking.GetOrAdd(tool, _ => new StrongBox<int>());
      var second = _secondQuestion.GetOrAdd(tool, _ => new ManualResetEventSlim());
      if (Interlocked.Increment(ref asking.Value) > 1)
      {
        _askedTwiceAtOnce = true;
        second.Set();
      }

      second.Wait(TimeSpan.FromMilliseconds(200));
      Interlocked.Decrement(ref asking.Value);
      return args is ["auth", "status"] ? $$"""{ "loggedIn": {{claudeSignedIn.ToString().ToLowerInvariant()}} }""" : "1.2.3\nmore";
    });

  [Then("no agent tool was asked two questions at once")]
  public void ThenNoAgentToolWasAskedTwoQuestionsAtOnce()
  {
    Assert.True(_agentToolsStarted > 0, "no agent tool was asked");
    Assert.False(_askedTwiceAtOnce, "an agent tool was asked two questions at once");
  }

  [When("the setup is checked without the agents")]
  public async Task WhenTheSetupIsCheckedWithoutTheAgents() => _report = await _machine.CheckAsync(SetupCommand.WithoutAgents);

  [Then("no agent tool was started")]
  public void ThenNoAgentToolWasStarted() => Assert.Equal(0, _agentToolsStarted);

  [When("the setup is checked")]
  public async Task WhenTheSetupIsChecked() => _report = await _machine.CheckAsync();

  [When("the wizard saves these settings:")]
  public async Task WhenTheWizardSavesTheseSettings(DataTable table)
  {
    var settings = new JsonObject();
    foreach (var row in table.Rows)
    {
      settings[row["setting"]] = row["value"];
    }

    await WhenTheWizardSaves(settings.ToJsonString());
    Assert.True(_save.Exit == 0, _save.Error);
  }

  [When(@"^the wizard saves (\{.*\})$")]
  public async Task WhenTheWizardSaves(string json) => _save = await _machine.SetupAsync(json, "save");

  [When("the wizard stores the token {string} as {string}")]
  public Task WhenTheWizardStoresTheToken(string name, string value) => _machine.StoreSecretAsync(name, value);

  [When("the desktop backend starts with that data folder")]
  public void WhenTheDesktopBackendStarts() => Start("00:00:00.05");

  // The demo's fake Jira answers at once, so its tickets are synced before the first request.
  [When("the desktop backend starts in demo mode with that data folder")]
  public void WhenTheDesktopBackendStartsInDemoMode() => Start("00:00:30");

  // A real system that is not there must not hold up the start.
  private void Start(string syncTimeout)
  {
    // Only what the desktop app passes as arguments: the mode and the systems come from settings.json.
    _app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
      b.UseSetting("Factory:Hosting", "Desktop");
      b.UseSetting("Factory:Secrets", "Protected");
      b.UseSetting("Factory:DataDirectory", _machine.DataDirectory);
      b.UseSetting("Factory:StateDirectory", _state.Path);
      b.UseSetting("Factory:SchedulerEnabled", "false");
      b.UseSetting("Factory:StartupSyncTimeout", syncTimeout);
      b.UseEnvironment("Development");
    });
  }

  [When("the desktop backend stops")]
  public void WhenTheDesktopBackendStops()
  {
    _app?.Dispose();
    _app = null;
    // SQLite pools its connections; the next backend must find the files free, as after a real stop.
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
  }

  [When("the demo's database is put where a backend from before ADR-0064 kept it")]
  public void WhenTheDemosDatabaseIsWhereItUsedToBe()
  {
    // Before ADR-0064 the demo wrote <DataDirectory>/factory.db, the file real mode opens.
    var demo = Path.Combine(_machine.DataDirectory, "demo");
    File.Move(Path.Combine(demo, "factory.db"), Path.Combine(_machine.DataDirectory, "factory.db"));
    foreach (var extra in new[] { "-wal", "-shm" })
    {
      var file = Path.Combine(demo, "factory.db" + extra);
      if (File.Exists(file))
      {
        File.Move(file, Path.Combine(_machine.DataDirectory, "factory.db" + extra));
      }
    }

    Directory.Delete(demo, recursive: true);
  }

  [Then("the audit log records {string}")]
  public async Task ThenTheAuditLogRecords(string action) =>
    Assert.Contains(action, (await _app!.Services.GetRequiredService<Factory.Core.Audit.IAuditLog>().ListAsync(50)).Select(e => e.Action));

  [Then("the overview lists the ticket {string}")]
  public async Task ThenTheOverviewListsTheTicket(string key) =>
    Assert.Contains(key, (await OverviewAsync()).Tickets.Select(t => t.Key));

  [Then("the overview lists no ticket")]
  public async Task ThenTheOverviewListsNoTicket() => Assert.Empty((await OverviewAsync()).Tickets);

  private async Task<OverviewDto> OverviewAsync()
  {
    var client = _app!.CreateClient();
    client.DefaultRequestHeaders.Authorization = new("Bearer", _app.Services.GetRequiredService<DesktopSession>().Token);
    return (await client.GetFromJsonAsync<OverviewDto>("/api/overview", WebApiSteps.Json))!;
  }

  [Then("real mode is not ready")]
  public void ThenRealModeIsNotReady() => Assert.False(_report!.Ready);

  [Then("real mode is ready")]
  public void ThenRealModeIsReady() =>
    Assert.True(_report!.Ready, string.Join("; ", _report.Items.SelectMany(i => i.Missing).Concat(_report.Hosting)));

  [Then("the check names these as missing:")]
  public void ThenTheCheckNamesTheseAsMissing(DataTable table) =>
    Assert.Equal(
      table.Rows.Select(r => (r["item"], r["missing"])),
      _report!.Items.Select(i => (i.Key, string.Join(", ", i.Missing))));

  [Then("the check has created no file in the data folder")]
  public void ThenTheCheckCreatedNoFile() => Assert.Empty(_machine.Entries());

  [Then("the mode is still {string}")]
  public void ThenTheModeIsStill(string mode) => Assert.Equal(mode, _report!.Mode);

  [Then("the saved settings hold the GitHub repository {string} and use GitHub Issues and GitHub Actions")]
  public void ThenTheSavedSettingsHoldTheGitHubRepository(string repository)
  {
    var factory = JsonNode.Parse(File.ReadAllText(_machine.SettingsFile))!["Factory"]!;
    Assert.Equal(
      ("GitHub", repository, "GitHubIssues", "GitHubActions", "https://api.github.com", null),
      ((string?)factory["SourceControl"], $"{(string?)factory["Repository"]!["Owner"]}/{(string?)factory["Repository"]!["Name"]}", (string?)factory["IssueTracker"], (string?)factory["BuildServer"],
        (string?)factory["GitHub"]!["BaseUrl"], (string?)factory["GitHub"]!["GitUrl"]));
  }

  [Then("the check shows the repository address {string}")]
  public void ThenTheCheckShowsTheRepositoryAddress(string address) => Assert.Equal(address, _report!.Settings.RepositoryUrl);

  [Then("the check lists the agents {string} as installed")]
  public void ThenTheCheckListsTheAgents(string executors) =>
    Assert.Equal(executors.Split(", "), _report!.Agents!.Where(a => a.Found).Select(a => a.Executor));

  [Then("the settings file holds no token value")]
  public void ThenTheSettingsFileHoldsNoTokenValue()
  {
    var text = File.ReadAllText(_machine.SettingsFile);
    Assert.DoesNotContain("-value", text);
    Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
  }

  [Then("the check asks for the tokens {string}")]
  public void ThenTheCheckAsksForTheTokens(string names) =>
    Assert.Equal(names.Split(", "), _report!.Secrets.Select(s => s.Name));

  [Then("the check shows only the token {string} as stored")]
  public void ThenTheCheckShowsOnlyTheTokenAsStored(string name) =>
    Assert.Equal([name], _report!.Secrets.Where(s => s.Stored).Select(s => s.Name));

  [Then("saving fails naming {string}")]
  public void ThenSavingFailsNaming(string named)
  {
    Assert.Equal(1, _save.Exit);
    Assert.Contains(named, _save.Error);
  }

  [Then("there is no settings file")]
  public void ThenThereIsNoSettingsFile() => Assert.False(File.Exists(_machine.SettingsFile));

  [Then("the health page names the mode {string} and the Jira project {string}")]
  public async Task ThenTheHealthPageNamesTheMode(string mode, string project)
  {
    var client = _app!.CreateClient();
    client.DefaultRequestHeaders.Authorization = new("Bearer", _app.Services.GetRequiredService<DesktopSession>().Token);
    var health = (await client.GetFromJsonAsync<HealthDto>("/api/health", WebApiSteps.Json))!;
    Assert.Equal((mode, "Desktop", $"JiraClient (project {project})"), (health.Mode, health.Hosting, health.Jira));
  }

  public void Dispose()
  {
    _app?.Dispose();
    _machine.Dispose();
    _state.Dispose();
    foreach (var question in _secondQuestion.Values)
    {
      question.Dispose();
    }
  }
}
