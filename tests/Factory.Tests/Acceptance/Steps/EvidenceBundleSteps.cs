using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Core.Outbound;
using Factory.Core.Secrets;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of EvidenceBundle.feature (REQ-j3p3). The night comes from <see cref="DemoNightSteps"/>.</summary>
[Binding]
public sealed class EvidenceBundleSteps(DemoContext demo)
{
  private const string SecretName = "evidence-test-secret";

  // A line of the canned ACME-102 v2 patch: a "secret" the rejected run's evidence would carry.
  private const string SecretInPatch = "ArgumentOutOfRangeException.ThrowIfLessThan(celsius, MinTarget);";

  private byte[]? _download;
  private string? _cacheControl;
  private string? _fileName;
  private EvidenceCheckDto? _check;
  private byte[]? _before;

  private IServiceProvider Services => demo.RequireApp().Services;

  [Given("the factory runs in demo mode guarding a secret whose value is in the ACME-102 patch")]
  public void GivenDemoModeGuardingASecret() => demo.App = new DemoApp
  {
    ExtraServices = services => services.AddSingleton(new SecretLeakCheck([new OneSecret(SecretName, SecretInPatch)], [new GuardedSecret(SecretName)])),
  };

  [When("I download the run's evidence bundle")]
  public async Task WhenIDownload()
  {
    using var client = Client();
    using var response = await client.GetAsync($"/api/runs/{(await RunAsync()).Id}/evidence");
    response.EnsureSuccessStatusCode();
    _download = await response.Content.ReadAsByteArrayAsync();
    _cacheControl = response.Headers.CacheControl?.ToString();
    _fileName = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName;
  }

  [When("I check the run's evidence bundle")]
  public async Task WhenICheck()
  {
    using var client = Client();
    _check = await client.GetFromJsonAsync<EvidenceCheckDto>($"/api/runs/{(await RunAsync()).Id}/evidence/check", WebApiSteps.Json);
  }

  [When(@"^someone changes ([\w/.-]+) in the run's evidence bundle$")]
  public async Task WhenSomeoneChanges(string path)
  {
    var zip = Store.ZipOf((await RunAsync()).Id);
    using var archive = ZipFile.Open(zip, ZipArchiveMode.Update);
    archive.GetEntry(path)!.Delete();
    using var writer = new StreamWriter(archive.CreateEntry(path).Open());
    writer.Write("changed afterwards\n");
  }

  [When("the factory stopped after writing the run's evidence bundle but before recording it")]
  public async Task WhenTheWriteStoppedBeforeItWasRecorded()
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.OrderByDescending(r => r.Id).FirstAsync();
    run.EvidenceSha256 = null;
    run.EvidenceWrittenAt = null;
    run.EvidenceSize = null;
    await db.SaveChangesAsync();
  }

  [Then("the earlier files of the run's evidence bundle are kept aside")]
  public async Task ThenTheEarlierFilesAreKeptAside()
  {
    var id = (await RunAsync()).Id;
    Assert.Single(Directory.GetFiles(Store.Root, $"run-{id}-evidence.zip.unrecorded-*"));
    Assert.Single(Directory.GetFiles(Store.Root, $"run-{id}-evidence.zip.sha256.unrecorded-*"));
  }

  [When("the factory writes the run's evidence bundle again")]
  public async Task WhenTheFactoryWritesAgain()
  {
    var run = await RunAsync();
    _before = await File.ReadAllBytesAsync(Store.ZipOf(run.Id));
    await Services.GetRequiredService<EvidenceWriter>().WriteAsync(run.Id);
  }

  [Then(@"^the run's evidence bundle holds (.+)$")]
  public async Task ThenTheBundleHolds(string list)
  {
    var expected = list.Split([", ", " and "], StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToList();
    using var archive = await OpenAsync();
    Assert.Equal(expected, archive.Entries.Select(e => e.FullName).Where(n => !n.EndsWith(".sha256", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList());
  }

  [Then("the evidence manifest lists the SHA-256 of every other file in it")]
  public async Task ThenTheManifestListsEveryFile()
  {
    using var archive = await OpenAsync();
    var files = Manifest(archive).GetProperty("files").EnumerateArray().ToDictionary(f => f.GetProperty("path").GetString()!, f => f.GetProperty("sha256").GetString()!);
    var others = archive.Entries.Where(e => e.FullName != EvidenceContents.Manifest).ToList();
    Assert.Equal(others.Count, files.Count);
    Assert.All(others, e => Assert.Equal(files[e.FullName], Sha256(Read(e))));
  }

  [Then("the evidence audit.jsonl holds the run's start and end, the push, the pull request and the Jira comment")]
  public async Task ThenTheAuditHoldsTheWrites()
  {
    using var archive = await OpenAsync();
    var actions = Text(archive, "audit.jsonl").Split('\n', StringSplitOptions.RemoveEmptyEntries)
      .Select(l => JsonDocument.Parse(l).RootElement.GetProperty("action").GetString()).ToList();
    Assert.Superset(new HashSet<string?> { "run.plan", "run.start", "run.finish", OutboundWriter.BranchPush, OutboundWriter.PullRequest, OutboundWriter.JiraComment }, actions.ToHashSet());
    Assert.True(actions.IndexOf("run.start") < actions.IndexOf("run.finish"), "oldest first");
  }

  [Then("the evidence outbound.json names the run's branch and pull request")]
  public async Task ThenOutboundNamesTheBranch()
  {
    var run = await RunAsync();
    using var archive = await OpenAsync();
    var outbound = JsonDocument.Parse(Text(archive, "outbound.json")).RootElement;
    Assert.Equal(run.Result!.Branch, outbound.GetProperty("branch").GetString());
    Assert.Equal(run.Result.PullRequestId, outbound.GetProperty("pullRequestId").GetInt32());
    Assert.Contains(outbound.GetProperty("writes").EnumerateArray(), w => w.GetProperty("action").GetString() == OutboundWriter.PullRequest);
  }

  [Then(@"^the audit log records ""([\w.]+)"" for the run with the bundle's SHA-256$")]
  public async Task ThenTheAuditLogRecordsTheHash(string action)
  {
    var run = await RunAsync();
    var entry = Assert.Single(await AuditAsync(action, run.Id));
    Assert.Equal(run.EvidenceSha256, entry.Details);
    Assert.Equal(Sha256(await File.ReadAllBytesAsync(Store.ZipOf(run.Id))), entry.Details);
  }

  [Then(@"^the audit log records ""([\w.]+)"" for the run by ""([\w.]+)""$")]
  public async Task ThenTheAuditLogRecordsBy(string action, string actor) =>
    Assert.Contains(await AuditAsync(action, (await RunAsync()).Id), e => e.Actor == actor);

  [Then(@"^the audit log records ""([\w.]+)"" for the run once$")]
  public async Task ThenTheAuditLogRecordsOnce(string action) => Assert.Single(await AuditAsync(action, (await RunAsync()).Id));

  [Then("the run page shows the evidence bundle as written")]
  public async Task ThenTheRunPageShowsItWritten()
  {
    var run = await RunAsync();
    var evidence = (await DetailAsync(run.Id)).Evidence!;
    Assert.Equal(("Written", run.EvidenceSha256, new FileInfo(Store.ZipOf(run.Id)).Length), (evidence.State, evidence.Sha256, evidence.Size!.Value));
    Assert.NotNull(evidence.WrittenAt);
  }

  [Then(@"^the evidence verification.json says the run was not verified and names the patch guard's finding ""(.+)""$")]
  public async Task ThenVerificationNamesTheGuard(string finding)
  {
    using var archive = await OpenAsync();
    var verification = JsonDocument.Parse(Text(archive, "verification/verification.json")).RootElement;
    Assert.False(verification.GetProperty("verified").GetBoolean());
    Assert.Contains(verification.GetProperty("patchGuard").EnumerateArray(), f => f.GetString()!.Contains(finding, StringComparison.Ordinal));
  }

  [Then("the run's evidence bundle lists nothing as missing")]
  public async Task ThenNothingIsMissing()
  {
    using var archive = await OpenAsync();
    Assert.Empty(Manifest(archive).GetProperty("missing").EnumerateArray());
    Assert.Empty((await DetailAsync((await RunAsync()).Id)).Evidence!.Missing);
  }

  // The context bundle's visible features may share steps with the hidden ones; like REQ-011 AC5, it holds no whole
  // hidden scenario. Every other file but the test output the run page shows holds none of their steps (REQ-j3p3 AC5).
  [Then("no file of the run's evidence bundle holds a hidden scenario, and none but the context bundle and the test output holds one of its steps")]
  public async Task ThenNoFileHoldsAHiddenScenario()
  {
    var run = await RunAsync();
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == run.RefinementId);
    var scenarios = refinement.HiddenScenarios.Select(h => h.Content.Trim()).ToList();
    var steps = scenarios.SelectMany(c => c.Split('\n'))
      .Select(l => l.Trim())
      .Where(l => l.StartsWith("Given ", StringComparison.Ordinal) || l.StartsWith("When ", StringComparison.Ordinal) || l.StartsWith("Then ", StringComparison.Ordinal))
      .ToList();
    Assert.NotEmpty(steps);
    using var archive = await OpenAsync();
    foreach (var entry in archive.Entries)
    {
      var context = entry.FullName.EndsWith(".zip", StringComparison.Ordinal);
      var texts = context ? Inner(Read(entry)) : [Encoding.UTF8.GetString(Read(entry))];
      var forbidden = context || entry.FullName == "verification/test-output.txt" ? scenarios : steps;
      Assert.All(texts, t => Assert.DoesNotContain(forbidden, f => t.Contains(f, StringComparison.Ordinal)));
    }
  }

  [Then("the evidence test output is the test output the run page shows")]
  public async Task ThenTheTestOutputIsTheShownOne()
  {
    var run = await RunAsync();
    using var archive = await OpenAsync();
    Assert.Equal((await DetailAsync(run.Id)).TestOutput, Text(archive, "verification/test-output.txt"));
  }

  [Then(@"^the download is the zip ([\w.-]+) with the recorded SHA-256 and is not cached$")]
  public async Task ThenTheDownloadIsTheZip(string name)
  {
    Assert.Equal(name, _fileName);
    Assert.Equal("no-store", _cacheControl);
    Assert.Equal((await RunAsync()).EvidenceSha256, Sha256(_download!));
  }

  [Then("the check says the evidence bundle is intact")]
  public void ThenTheCheckSaysIntact() => Assert.Equal((true, 0), (_check!.Intact, _check.Mismatches.Count));

  [Then(@"^the check names (.+) as changed$")]
  public void ThenTheCheckNames(string list)
  {
    Assert.False(_check!.Intact);
    Assert.Equal(list.Split([", ", " and "], StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal), _check.Mismatches.Order(StringComparer.Ordinal));
  }

  [Then("the run's evidence bundle is unchanged")]
  public async Task ThenTheBundleIsUnchanged() => Assert.Equal(_before, await File.ReadAllBytesAsync(Store.ZipOf((await RunAsync()).Id)));

  [Then("the run has no evidence bundle")]
  public async Task ThenTheRunHasNoBundle()
  {
    var run = await RunAsync();
    Assert.Null(run.EvidenceSha256);
    Assert.False(File.Exists(Store.ZipOf(run.Id)));
  }

  [Then(@"^the run page says the evidence bundle was not stored because ""(.+)""$")]
  public async Task ThenTheRunPageSaysRefused(string reason)
  {
    var evidence = (await DetailAsync((await RunAsync()).Id)).Evidence!;
    Assert.Equal("Refused", evidence.State);
    Assert.Contains(reason, evidence.Refusal);
  }

  [Then("the run page says the evidence bundle is pending")]
  public async Task ThenTheRunPageSaysPending() => Assert.Equal("Pending", (await DetailAsync((await RunAsync()).Id)).Evidence!.State);

  [Then("the run's evidence bundle cannot be downloaded")]
  public async Task ThenItCannotBeDownloaded()
  {
    using var client = Client();
    using var response = await client.GetAsync($"/api/runs/{(await RunAsync()).Id}/evidence");
    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  [When("a page of another site asks for the run's evidence bundle and its check")]
  public async Task WhenAnotherSiteAsks()
  {
    // A link, an image or a form of another site cannot send the request header.
    using var client = demo.RequireApp().CreateClient();
    var id = (await RunAsync()).Id;
    using var download = await client.GetAsync($"/api/runs/{id}/evidence");
    using var check = await client.GetAsync($"/api/runs/{id}/evidence/check");
    _withoutHeader = [download.StatusCode, check.StatusCode];
  }

  [Then("both requests are refused")]
  public void ThenBothAreRefused() => Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest], _withoutHeader);

  [Then(@"^the audit log records no ""(.+)"" for the run$")]
  public async Task ThenTheAuditLogRecordsNone(string action)
  {
    var id = (await RunAsync()).Id;
    var page = await Services.GetRequiredService<Factory.Core.Audit.IAuditLog>().PageAsync(null, 1000);
    Assert.DoesNotContain(page.Entries, e => e.Action == action && e.Target == $"run {id}");
  }

  private HttpStatusCode[] _withoutHeader = [];

  // As the UI asks: with the request header, which the audited download and the check need (REQ-j3p3 AC6).
  private HttpClient Client()
  {
    var client = demo.RequireApp().CreateClient();
    client.DefaultRequestHeaders.Add(Factory.Web.Api.FactoryApi.RequestHeader, "1");
    return client;
  }

  [Then("the review board names the run's evidence by the first 12 characters of its SHA-256")]
  public async Task ThenTheBoardNamesTheEvidence()
  {
    var run = await RunAsync();
    using var client = demo.RequireApp().CreateClient();
    var board = (await client.GetFromJsonAsync<List<BoardEntryDto>>("/api/review", WebApiSteps.Json))!;
    var entry = Assert.Single(board, e => e.PullRequestId == run.Result!.PullRequestId);
    Assert.Equal(new BoardEvidenceDto(run.Id, false, run.EvidenceSha256![..12]), Assert.Single(entry.Evidence!));
  }

  [Then(@"^the evidence critic-rounds.json holds the rounds ""(.+)"" then ""(.+)""$")]
  public async Task ThenCriticRoundsHoldTheRounds(string first, string second)
  {
    using var archive = await OpenAsync();
    var rounds = JsonDocument.Parse(Text(archive, "verification/critic-rounds.json")).RootElement.GetProperty("rounds");
    Assert.Equal([first, second], rounds.EnumerateArray().Select(r => r.GetProperty("outcome").GetString()));
  }

  [Then("the evidence critic-rounds.json holds every escalation of the run with why a person must decide it")]
  public async Task ThenCriticRoundsHoldTheEscalations()
  {
    var run = await RunAsync();
    Assert.NotEmpty(run.Result!.Escalations);
    using var archive = await OpenAsync();
    var escalations = JsonDocument.Parse(Text(archive, "verification/critic-rounds.json")).RootElement.GetProperty("escalations");
    Assert.Equal(
      run.Result.Escalations.Select(e => (e.FilePath, e.Line, e.Category, e.Why)),
      escalations.EnumerateArray().Select(e => (e.GetProperty("file").GetString()!, e.GetProperty("line").GetInt32(), e.GetProperty("category").GetString()!, e.GetProperty("why").GetString()!)));
  }

  [Then(@"^the evidence manifest marks ([\w.-]+) as untrusted$")]
  public async Task ThenTheManifestMarksUntrusted(string name)
  {
    using var archive = await OpenAsync();
    var file = Manifest(archive).GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString()!.EndsWith("/" + name, StringComparison.Ordinal));
    Assert.True(file.GetProperty("untrusted").GetBoolean());
  }

  private EvidenceStore Store => Services.GetRequiredService<EvidenceStore>();

  private async Task<Run> RunAsync()
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.Runs.AsNoTracking().Include(r => r.Result).OrderByDescending(r => r.Id).FirstAsync();
  }

  private async Task<List<AuditEntry>> AuditAsync(string action, int runId)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var target = $"run {runId}";
    return await db.AuditEntries.AsNoTracking().Where(e => e.Action == action && e.Target == target).ToListAsync();
  }

  private async Task<RunDetailDto> DetailAsync(int runId)
  {
    using var client = demo.RequireApp().CreateClient();
    return (await client.GetFromJsonAsync<RunDetailDto>($"/api/runs/{runId}", WebApiSteps.Json))!;
  }

  private async Task<ZipArchive> OpenAsync() => ZipFile.OpenRead(Store.ZipOf((await RunAsync()).Id));

  private static JsonElement Manifest(ZipArchive archive) => JsonDocument.Parse(Text(archive, EvidenceContents.Manifest)).RootElement;

  private static string Text(ZipArchive archive, string path) => Encoding.UTF8.GetString(Read(archive.GetEntry(path)!));

  private static byte[] Read(ZipArchiveEntry entry)
  {
    using var stream = entry.Open();
    using var copy = new MemoryStream();
    stream.CopyTo(copy);
    return copy.ToArray();
  }

  private static List<string> Inner(byte[] zip)
  {
    using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
    return archive.Entries.Select(e => Encoding.UTF8.GetString(Read(e))).ToList();
  }

  private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

  private sealed class OneSecret(string name, string value) : ISecretProvider
  {
    public Task<string> GetSecretAsync(string secret, CancellationToken ct = default) =>
      secret == name ? Task.FromResult(value) : throw new SecretNotFoundException(secret);
  }
}
