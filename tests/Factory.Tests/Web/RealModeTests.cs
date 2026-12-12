using System.Net;
using Factory.Connectors.Fakes;
using Factory.Core;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Executors.BuildAgent;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-031, ADR-0033: what real mode needs, and a start that survives an unreachable Jira.</summary>
public sealed class RealModeTests
{
  private static FactoryOptions Good(FactoryHosting hosting = FactoryHosting.Desktop) =>
    new() { Mode = FactoryMode.Production, Hosting = hosting, Secrets = SecretStore.Protected };

  [Fact]
  public void Problems_WhenTheSetupIsComplete_ShouldBeEmpty()
  {
    Assert.Empty(RealMode.Problems(Good(), new CopilotSdkOptions { Enabled = true }, new ClaudeOptions(), new BuildAgentExecutorOptions()));
  }

  [Fact]
  public void Problems_WhenOnlyClaudeIsEnabled_ShouldBeEmpty()
  {
    // Claude alone serves the refinement chat and the review (ADR-0039).
    Assert.Empty(RealMode.Problems(Good(), new CopilotSdkOptions(), new ClaudeOptions { Enabled = true }, new BuildAgentExecutorOptions()));
  }

  [Fact]
  public void Problems_WhenTheBuildAgentExecutorRunsBehindAServer_ShouldNotNameIt()
  {
    // Only a loopback desktop backend is out of the build agents' reach (ADR-0030).
    var problems = RealMode.Problems(Good(FactoryHosting.Server), new CopilotSdkOptions { Enabled = true }, new ClaudeOptions(), new BuildAgentExecutorOptions { Enabled = true });

    Assert.Empty(problems);
  }

  [Fact]
  public void EnsureCanStart_WhenEverythingIsMissing_ShouldNameEachProblemOnItsOwnLine()
  {
    var error = Assert.Throws<InvalidOperationException>(() => RealMode.EnsureCanStart(
      new FactoryOptions { Mode = FactoryMode.Production }, new CopilotSdkOptions(), new ClaudeOptions(), new BuildAgentExecutorOptions()));

    Assert.Equal(4, error.Message.Split(Environment.NewLine).Length);
  }

  [Fact]
  public void Startup_WhenRealModeIsHostedOnAServer_ShouldFailUntilWindowsAuthenticationExists()
  {
    using var app = new RealModeApp();
    app.Settings["Factory:Hosting"] = "Server";

    var error = Assert.Throws<InvalidOperationException>(() => app.Services);

    Assert.Contains("REQ-018", error.Message);
  }

  [Fact]
  public void Startup_WhenHostingIsServerInDemoMode_ShouldFailUntilWindowsAuthenticationExists()
  {
    using var data = new TempDirectory();
    using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
      b.UseSetting("Factory:Hosting", "Server");
      b.UseSetting("Factory:DataDirectory", data.Path);
      b.UseSetting("Factory:SchedulerEnabled", "false");
    });

    var error = Assert.Throws<InvalidOperationException>(() => app.Services);

    Assert.Contains("REQ-018", error.Message);
  }

  [Fact]
  public async Task TrySyncAsync_WhenJiraFails_ShouldKeepTheSnapshotsAndReportTheError()
  {
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var sync = app.Services.GetRequiredService<TicketSync>();
    var before = await TicketCountAsync(app);
    jira.Failure = new ConnectorException("Jira", HttpStatusCode.ServiceUnavailable, "GET /rest/api/2/search failed with 503");

    var synced = await sync.TrySyncAsync("test");

    Assert.Equal((false, null, "Jira: GET /rest/api/2/search failed with 503", before), (synced, sync.Last!.Tickets, sync.Last.Error, await TicketCountAsync(app)));
  }

  public static TheoryData<Exception> JiraAndTokenProblems() => new()
  {
    // A base URL without Jira's context path, or a proxy that answers 404 during maintenance.
    new KeyNotFoundException("Project ACME does not exist"),
    new Factory.Core.Secrets.SecretUnreadableException("jira-token", "it was stored by another user or with a lost key ring"),
    new Factory.Core.Secrets.SecretNotFoundException("jira-token"),
    new HttpRequestException("Name or service not known (jira.example.test:443)"),
  };

  [Theory]
  [MemberData(nameof(JiraAndTokenProblems))]
  public async Task TrySyncAsync_WhenJiraOrTheTokenIsTheProblem_ShouldReportIt(Exception problem)
  {
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var sync = app.Services.GetRequiredService<TicketSync>();
    jira.Failure = problem;

    Assert.False(await sync.TrySyncAsync("test"));
    Assert.Equal(problem.Message, sync.Last!.Error);
  }

  [Fact]
  public async Task TrySyncAsync_WhenJiraDoesNotAnswerInTime_ShouldReportTheTimeout()
  {
    // A Jira behind a VPN that is not up yet: the backend must listen anyway (REQ-031 AC5).
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var sync = app.Services.GetRequiredService<TicketSync>();
    jira.Hangs = true;

    Assert.False(await sync.TrySyncAsync("test", TimeSpan.FromMilliseconds(50)));
    Assert.Equal("Jira did not answer within 0.05 s", sync.Last!.Error);
  }

  [Fact]
  public async Task TrySyncAsync_WhenJiraAnswers_ShouldReportTheCount()
  {
    using var app = new DemoApp();
    var sync = app.Services.GetRequiredService<TicketSync>();

    Assert.True(await sync.TrySyncAsync("test"));
    Assert.Equal((await TicketCountAsync(app), (string?)null), (sync.Last!.Tickets, sync.Last.Error));
  }

  [Fact]
  public async Task SyncAsync_WhenTheTrackerNoLongerListsATicket_ShouldRemoveItAndKeepItsRefinement()
  {
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using (var db = await contexts.CreateDbContextAsync())
    {
      db.Tickets.Add(new Ticket { Key = "OLD-7", Summary = "From another tracker" });
      db.Refinements.Add(new Refinement { TicketKey = "OLD-7" });
      await db.SaveChangesAsync();
    }

    await app.Services.GetRequiredService<TicketSync>().SyncAsync("test");

    await using var check = await contexts.CreateDbContextAsync();
    Assert.Equal(
      (false, true, true),
      (await check.Tickets.AnyAsync(t => t.Key == "OLD-7"), await check.Tickets.AnyAsync(t => t.Key == "ACME-101"), await check.Refinements.AnyAsync(r => r.TicketKey == "OLD-7")));
  }

  [Fact]
  public async Task SyncAsync_WhenASnapshotIsWrittenAfterTheListWasRead_ShouldKeepIt()
  {
    // REQ-002 AC28: the issue a new feature's approval just created, which the list could not name yet.
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    var later = app.Services.GetRequiredService<TimeProvider>().GetUtcNow().AddMinutes(1);
    await using (var db = await contexts.CreateDbContextAsync())
    {
      db.Tickets.Add(new Ticket { Key = "ACME-999", Summary = "Just created", SyncedAt = later });
      await db.SaveChangesAsync();
    }

    await app.Services.GetRequiredService<TicketSync>().SyncAsync("test");

    await using var check = await contexts.CreateDbContextAsync();
    Assert.True(await check.Tickets.AnyAsync(t => t.Key == "ACME-999"));
  }

  [Fact]
  public async Task TrySyncAsync_WhenTheFailureIsABug_ShouldThrowIt()
  {
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var sync = app.Services.GetRequiredService<TicketSync>();
    jira.Failure = new InvalidOperationException("a bug");

    await Assert.ThrowsAsync<InvalidOperationException>(() => sync.TrySyncAsync("test"));
  }

  [Fact]
  public async Task TrySyncAsync_WhenTheCallerCancels_ShouldThrow()
  {
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var sync = app.Services.GetRequiredService<TicketSync>();
    using var cancelled = new CancellationTokenSource();
    await cancelled.CancelAsync();
    jira.Failure = new TaskCanceledException();

    await Assert.ThrowsAsync<TaskCanceledException>(() => sync.TrySyncAsync("test", ct: cancelled.Token));
  }

  [Fact]
  public async Task TrySyncAsync_WhenTheRequestTimesOut_ShouldReportIt()
  {
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    var sync = app.Services.GetRequiredService<TicketSync>();
    jira.Failure = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.");

    Assert.False(await sync.TrySyncAsync("test"));
    Assert.Contains("Timeout", sync.Last!.Error);
  }

  [Fact]
  public async Task SyncAsync_WhenATicketChangedInTheTracker_ShouldUpdateOnlyThatTicket()
  {
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    var sync = app.Services.GetRequiredService<TicketSync>();
    await sync.SyncAsync("test");
    Dictionary<string, DateTimeOffset> before;
    await using (var db = await contexts.CreateDbContextAsync())
    {
      before = await db.Tickets.ToDictionaryAsync(t => t.Key, t => t.SyncedAt);
      // The snapshot differs from the tracker, as after an edit in Jira.
      (await db.Tickets.SingleAsync(t => t.Key == "ACME-101")).Summary = "Outdated";
      await db.SaveChangesAsync();
    }

    app.Time.Advance(TimeSpan.FromMinutes(1));
    await sync.SyncAsync("test");

    await using var check = await contexts.CreateDbContextAsync();
    var changed = (await check.Tickets.ToListAsync()).Where(t => t.SyncedAt != before[t.Key]).Select(t => t.Key);
    Assert.Equal(["ACME-101"], changed);
  }

  [Fact]
  public async Task TickAsync_WhenNothingChanged_ShouldRecordNoAuditEntry()
  {
    using var app = new DemoApp();
    var contexts = app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using var db = await contexts.CreateDbContextAsync();
    var before = await db.AuditEntries.CountAsync(e => e.Action == TicketSync.AuditAction);

    await app.Services.GetRequiredService<TicketSyncLoop>().TickAsync();

    Assert.Equal(before, await db.AuditEntries.CountAsync(e => e.Action == TicketSync.AuditAction));
  }

  [Fact]
  public async Task TickAsync_WhenTheTrackerFails_ShouldReportItAndNotThrow()
  {
    var jira = new SwitchableJira();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => jira.Wrap(DemoData.CreateJira(sp.GetRequiredService<TimeProvider>()))) };
    jira.Failure = new HttpRequestException("Name or service not known (jira.example.test:443)");

    await app.Services.GetRequiredService<TicketSyncLoop>().TickAsync();

    Assert.Equal("Name or service not known (jira.example.test:443)", app.Services.GetRequiredService<TicketSync>().Last!.Error);
  }

  private static async Task<int> TicketCountAsync(DemoApp app)
  {
    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.Tickets.CountAsync();
  }

  /// <summary>The demo Jira, until <see cref="Failure"/> is set: then listing the issues throws it.</summary>
  private sealed class SwitchableJira
  {
    public Exception? Failure { get; set; }

    /// <summary>Listing the issues waits until it is cancelled.</summary>
    public bool Hangs { get; set; }

    public IIssueTracker Wrap(IIssueTracker inner) => new Tracker(inner, this);

    private sealed class Tracker(IIssueTracker inner, SwitchableJira owner) : IIssueTracker
    {
      public async Task<IReadOnlyList<Issue>> ListIssuesAsync(string projectKey, CancellationToken ct = default)
      {
        if (owner.Hangs)
        {
          await Task.Delay(Timeout.Infinite, ct);
        }

        return owner.Failure is { } failure ? throw failure : await inner.ListIssuesAsync(projectKey, ct);
      }

      public Task<Issue?> GetIssueAsync(string key, CancellationToken ct = default) => inner.GetIssueAsync(key, ct);

      public Task<IssueComment> AddCommentAsync(string issueKey, string body, CancellationToken ct = default) => inner.AddCommentAsync(issueKey, body, ct);

      public Task<Issue> CreateSubTaskAsync(string parentKey, string summary, string description, CancellationToken ct = default) =>
        inner.CreateSubTaskAsync(parentKey, summary, description, ct);

      public Task<Issue> CreateIssueAsync(string projectKey, NewIssue issue, CancellationToken ct = default) => inner.CreateIssueAsync(projectKey, issue, ct);

      public IReadOnlyList<string> FeatureIssueTypes => inner.FeatureIssueTypes;

      public string? StatusFor(WorkflowStep workflowStep) => inner.StatusFor(workflowStep);

      public Task TransitionAsync(string issueKey, string status, CancellationToken ct = default) => inner.TransitionAsync(issueKey, status, ct);
    }
  }
}
