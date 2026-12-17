using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-j3p3 AC3, AC4, AC6, AC11: writing a run's evidence bundle outside the night, and what the run page shows.</summary>
public sealed class EvidenceWriterTests : IDisposable
{
  private readonly DemoApp _app = new();

  public void Dispose() => _app.Dispose();

  private EvidenceWriter Writer => _app.Services.GetRequiredService<EvidenceWriter>();

  private EvidenceStore Store => _app.Services.GetRequiredService<EvidenceStore>();

  private async Task<int> AddRunAsync(RunStatus status)
  {
    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = new Run { TicketKey = "ACME-101", RunType = "implement-ticket", PromptVersion = "v2", Executor = FakeExecutor.ExecutorName, Status = status, Night = new DateOnly(2026, 12, 15), PlannedBy = "demo.developer" };
    db.Runs.Add(run);
    await db.SaveChangesAsync();
    return run.Id;
  }

  private async Task<Run> RunAsync(int id)
  {
    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.Runs.AsNoTracking().SingleAsync(r => r.Id == id);
  }

  private async Task<List<AuditEntry>> AuditAsync(string action)
  {
    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    return await db.AuditEntries.AsNoTracking().Where(e => e.Action == action).ToListAsync();
  }

  [Fact]
  public async Task WriteAsync_WhenTheRunEndedWithNothing_ShouldStoreABundleThatListsWhatIsMissing()
  {
    var id = await AddRunAsync(RunStatus.Cancelled);

    await Writer.WriteAsync(id);

    var run = await RunAsync(id);
    Assert.NotNull(run.EvidenceSha256);
    Assert.Contains("result/: The run ended without a result.", run.EvidenceMissing);
    Assert.True(Store.Check(id, run.EvidenceSha256!).Intact);
    Assert.Equal("Written", EvidenceDto.From(run).State);
  }

  [Fact]
  public async Task WriteAsync_WhenTheBundleCannotBeStored_ShouldKeepTheReasonOnTheRunAndAuditIt()
  {
    var id = await AddRunAsync(RunStatus.Failed);
    Directory.CreateDirectory(Path.GetDirectoryName(Store.Root)!);
    await File.WriteAllTextAsync(Store.Root, "a file where the folder should be");

    await Writer.WriteAsync(id);

    var run = await RunAsync(id);
    Assert.Null(run.EvidenceSha256);
    // The exception names folders of this machine: only the fixed sentence is kept.
    Assert.Equal(EvidenceWriter.WriteFailed, run.EvidenceRefusal);
    var dto = EvidenceDto.From(run);
    Assert.Equal(("Refused", run.EvidenceRefusal), (dto.State, dto.Refusal));
    Assert.Equal($"run {id}", Assert.Single(await AuditAsync("evidence.refused")).Target);
  }

  [Fact]
  public async Task WriteAsync_WhenTheRunWasRefusedBefore_ShouldNotTryAgain()
  {
    var id = await AddRunAsync(RunStatus.Failed);
    Directory.CreateDirectory(Path.GetDirectoryName(Store.Root)!);
    await File.WriteAllTextAsync(Store.Root, "blocked");
    await Writer.WriteAsync(id);
    File.Delete(Store.Root);

    await Writer.WriteAsync(id);

    Assert.Null((await RunAsync(id)).EvidenceSha256);
    Assert.Single(await AuditAsync("evidence.refused"));
  }

  [Fact]
  public async Task CheckAndDownload_WhenTheRunHasNoBundle_ShouldGiveNothingAndAuditNothing()
  {
    var id = await AddRunAsync(RunStatus.Succeeded);

    Assert.Null(await Writer.CheckAsync(id, "demo.developer"));
    Assert.Null(await Writer.DownloadAsync(id, "demo.developer"));
    Assert.Empty(await AuditAsync("evidence.download"));
  }

  [Fact]
  public async Task DownloadAsync_WhenTheZipIsGone_ShouldGiveNothing()
  {
    var id = await AddRunAsync(RunStatus.Cancelled);
    await Writer.WriteAsync(id);
    File.Delete(Store.ZipOf(id));

    Assert.Null(await Writer.DownloadAsync(id, "demo.developer"));
  }

  [Fact]
  public async Task WriteAsync_WhenAnEarlierWriteStoppedBeforeTheRunRecordedIt_ShouldSetItAsideAndWriteAnIntactBundle()
  {
    var id = await AddRunAsync(RunStatus.Cancelled);
    Directory.CreateDirectory(Store.Root);
    await File.WriteAllTextAsync(Store.ZipOf(id), "half written");

    await Writer.WriteAsync(id);

    var run = await RunAsync(id);
    Assert.Null(run.EvidenceRefusal);
    Assert.True(Store.Check(id, run.EvidenceSha256!).Intact);
    var aside = Assert.Single(Directory.GetFiles(Store.Root, $"run-{id}-evidence.zip.unrecorded-*"));
    Assert.Equal("half written", await File.ReadAllTextAsync(aside));
    Assert.Single(await AuditAsync("evidence.unrecorded"));
  }

  [Fact]
  public async Task SetAsideUnrecorded_WhenNothingIsThere_ShouldMoveNothing() =>
    Assert.Null(Store.SetAsideUnrecorded(4711, DateTimeOffset.UnixEpoch));

  [Fact]
  public async Task CheckAsync_WhenTheRunDoesNotExist_ShouldSaySo() =>
    await Assert.ThrowsAsync<KeyNotFoundException>(() => Writer.CheckAsync(999, "demo.developer"));

  [Theory]
  [InlineData(RunStatus.Planned, "Pending")]
  [InlineData(RunStatus.Running, "Pending")]
  [InlineData(RunStatus.Succeeded, "Before")]
  [InlineData(RunStatus.Cancelled, "Before")]
  public void EvidenceDto_WhenTheRunHasNoBundle_ShouldSayWhy(RunStatus status, string state)
  {
    var dto = EvidenceDto.From(new Run { Status = status });

    Assert.Equal((state, (string?)null, 0), (dto.State, dto.Sha256, dto.Missing.Count));
  }
}
