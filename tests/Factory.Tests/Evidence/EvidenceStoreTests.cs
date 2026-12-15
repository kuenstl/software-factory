using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Tests.Support;

namespace Factory.Tests.Evidence;

/// <summary>REQ-j3p3 AC1, AC2, AC7, AC9: writing, sealing and checking evidence bundles. One store per test.</summary>
public sealed class EvidenceStoreTests : IDisposable
{
  private static readonly DateTimeOffset At = new(2026, 12, 15, 23, 0, 0, TimeSpan.Zero);

  private readonly TempDirectory _data = new();
  private readonly EvidenceStore _store;

  public EvidenceStoreTests() => _store = new EvidenceStore(Path.Combine(_data.Path, "evidence"));

  public void Dispose() => _data.Dispose();

  private static EvidenceContents Contents(int runId = 7) => new(
    [new("result/patch.diff", Encoding.UTF8.GetBytes("diff --git a/x b/x\n"), Untrusted: true), new("audit.jsonl", Encoding.UTF8.GetBytes("{}\n"))],
    [new("result/trajectory.jsonl", "The executor recorded no trajectory.")],
    new EvidenceRun(runId, "ACME-101", "implement-ticket", "fake", "v2", RunStatus.Succeeded, "abc123", "1.0.0", At));

  [Fact]
  public void Create_WhenContentsAreGiven_ShouldWriteTheFilesAndAManifestOfTheirHashes()
  {
    var stored = _store.Create(Contents());

    using var archive = ZipFile.OpenRead(stored.ZipPath);
    Assert.Equal(["audit.jsonl", "manifest.json", "result/patch.diff"], archive.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
    var manifest = JsonDocument.Parse(archive.GetEntry("manifest.json")!.Open()).RootElement;
    var patch = Assert.Single(manifest.GetProperty("files").EnumerateArray(), f => f.GetProperty("path").GetString() == "result/patch.diff");
    Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("diff --git a/x b/x\n"))), patch.GetProperty("sha256").GetString());
    Assert.True(patch.GetProperty("untrusted").GetBoolean());
    Assert.Equal("ACME-101", manifest.GetProperty("run").GetProperty("ticketKey").GetString());
    Assert.Equal("Succeeded", manifest.GetProperty("run").GetProperty("status").GetString());
    Assert.Equal("result/trajectory.jsonl", manifest.GetProperty("missing")[0].GetProperty("path").GetString());
  }

  [Fact]
  public void Create_WhenWritten_ShouldStoreTheZipsSha256BesideIt()
  {
    var stored = _store.Create(Contents());

    var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(stored.ZipPath)));
    Assert.Equal((hash, hash + "\n"), (stored.Sha256, File.ReadAllText(stored.ZipPath + ".sha256")));
    Assert.Equal(new FileInfo(stored.ZipPath).Length, stored.Size);
    Assert.Equal(_store.ZipOf(7), stored.ZipPath);
    Assert.Equal("run-7-evidence.zip", EvidenceStore.FileNameOf(7));
  }

  [Fact]
  public void Create_WhenTheRunAlreadyHasABundle_ShouldRefuseAndKeepTheFirst()
  {
    var first = _store.Create(Contents());

    Assert.Throws<InvalidOperationException>(() => _store.Create(Contents()));
    Assert.True(_store.Check(7, first.Sha256).Intact);
  }

  [Fact]
  public void Create_WhenTwoStoresGetTheSameContents_ShouldWriteTheSameBytes()
  {
    var first = _store.Create(Contents());
    var other = new EvidenceStore(Path.Combine(_data.Path, "other")).Create(Contents());

    Assert.Equal(first.Sha256, other.Sha256);
  }

  [Fact]
  public void Create_OnUnix_ShouldMakeTheFilesReadableByTheFactoryOnly()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var stored = _store.Create(Contents());

    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(stored.ZipPath));
    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(stored.ZipPath + ".sha256"));
  }

  [Fact]
  public void Check_WhenNothingChanged_ShouldBeIntact()
  {
    var stored = _store.Create(Contents());

    Assert.Equal([], _store.Check(7, stored.Sha256).Mismatches);
  }

  [Fact]
  public void Check_WhenAFileInTheZipChanged_ShouldNameTheZipAndTheFile()
  {
    var stored = _store.Create(Contents());
    Replace(stored.ZipPath, "result/patch.diff", "changed");

    var check = _store.Check(7, stored.Sha256);

    Assert.False(check.Intact);
    Assert.Equal(["result/patch.diff", "run-7-evidence.zip"], check.Mismatches.Order(StringComparer.Ordinal));
  }

  [Fact]
  public void Check_WhenTheChecksumFileWasRewrittenToMatch_ShouldStillCatchTheRecordedHash()
  {
    var stored = _store.Create(Contents());
    Replace(stored.ZipPath, "audit.jsonl", "[]");
    File.WriteAllText(stored.ZipPath + ".sha256", Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(stored.ZipPath))) + "\n");

    var check = _store.Check(7, stored.Sha256);

    Assert.Equal(["audit.jsonl", "run-7-evidence.zip", "run-7-evidence.zip.sha256"], check.Mismatches.Order(StringComparer.Ordinal));
  }

  [Fact]
  public void Check_WhenAFileWasAddedOrRemoved_ShouldNameIt()
  {
    var stored = _store.Create(Contents());
    using (var archive = ZipFile.Open(stored.ZipPath, ZipArchiveMode.Update))
    {
      archive.GetEntry("audit.jsonl")!.Delete();
      using var writer = new StreamWriter(archive.CreateEntry("extra.txt").Open());
      writer.Write("added");
    }

    var check = _store.Check(7, stored.Sha256);

    Assert.Contains("extra.txt", check.Mismatches);
    Assert.Contains("audit.jsonl (no longer there)", check.Mismatches);
  }

  [Fact]
  public void Check_WhenTheManifestIsGoneOrBroken_ShouldNameTheManifest()
  {
    var stored = _store.Create(Contents());
    Replace(stored.ZipPath, "manifest.json", "{ not json");

    Assert.Contains("manifest.json", _store.Check(7, stored.Sha256).Mismatches);

    using (var archive = ZipFile.Open(stored.ZipPath, ZipArchiveMode.Update))
    {
      archive.GetEntry("manifest.json")!.Delete();
    }

    Assert.Contains("manifest.json", _store.Check(7, stored.Sha256).Mismatches);
  }

  [Fact]
  public void Check_WhenTheZipIsNoLongerAZip_ShouldNameTheManifest()
  {
    var stored = _store.Create(Contents());
    File.WriteAllText(stored.ZipPath, "not a zip");

    Assert.Contains("manifest.json", _store.Check(7, stored.Sha256).Mismatches);
  }

  [Fact]
  public void Check_WhenTheZipIsGone_ShouldSaySo()
  {
    var stored = _store.Create(Contents());
    File.Delete(stored.ZipPath);

    Assert.Equal(["run-7-evidence.zip (no longer there)"], _store.Check(7, stored.Sha256).Mismatches);
  }

  [Fact]
  public void Check_WhenTheChecksumFileIsGone_ShouldNameIt()
  {
    var stored = _store.Create(Contents());
    File.Delete(stored.ZipPath + ".sha256");

    Assert.Equal(["run-7-evidence.zip.sha256"], _store.Check(7, stored.Sha256).Mismatches);
  }

  private static void Replace(string zip, string path, string content)
  {
    using var archive = ZipFile.Open(zip, ZipArchiveMode.Update);
    archive.GetEntry(path)!.Delete();
    using var writer = new StreamWriter(archive.CreateEntry(path).Open());
    writer.Write(content);
  }
}
