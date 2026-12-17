using System.IO.Compression;
using System.Reflection;
using System.Text;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Writes a run's evidence bundle when the run ends, checks it and serves it (REQ-j3p3, ADR-gs3c). Writing it never
/// changes the run's status: a bundle that cannot be stored keeps its reason on the run.
/// </summary>
public sealed class EvidenceWriter(
  IDbContextFactory<FactoryDbContext> contexts,
  EvidenceStore store,
  SecretLeakCheck leaks,
  IAuditLog audit,
  IOptions<FactoryOptions> options,
  TimeProvider time,
  ILogger<EvidenceWriter> log)
{
  /// <summary>The actor of the factory's own evidence entries.</summary>
  public const string Actor = "factory";

  /// <summary>The refusal of a bundle that could not be written; the cause is in the factory's log only.</summary>
  public const string WriteFailed = "Not stored: the evidence bundle could not be written; the factory's log says why.";

  /// <summary>The version of the factory that writes the bundle, for <c>manifest.json</c>.</summary>
  public static readonly string FactoryVersion =
    typeof(EvidenceWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

  private RepositoryRef Repository => new(options.Value.Repository.Owner, options.Value.Repository.Name);

  /// <summary>Writes the evidence bundle of a run that has ended; does nothing when the run already has one or a refusal.</summary>
  public async Task WriteAsync(int runId, CancellationToken ct = default)
  {
    try
    {
      await WriteOnceAsync(runId, ct);
    }
    catch (SecretLeakException e)
    {
      await RefuseAsync(runId, $"Not stored: it would contain the value of the secret '{e.SecretName}'.", ct);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogError(e, "The evidence bundle of run {RunId} could not be written", runId);
      // The exception's text names folders and accounts of this machine: it stays in the log.
      await RefuseAsync(runId, WriteFailed, ct);
    }
  }

  /// <summary>Checks a run's stored evidence bundle (REQ-j3p3 AC7); <c>null</c> when the run has none. A failed check is audited.</summary>
  public async Task<EvidenceCheck?> CheckAsync(int runId, string user, CancellationToken ct = default)
  {
    var run = await RunAsync(runId, ct);
    if (run.EvidenceSha256 is not { } recorded || run.DataRemovedAt is not null)
    {
      return null;
    }

    var check = store.Check(runId, recorded);
    if (!check.Intact)
    {
      await audit.RecordAsync(user, "evidence.mismatch", $"run {runId}", string.Join(", ", check.Mismatches), ct);
    }

    return check;
  }

  /// <summary>The zip of a run's stored evidence bundle, audited as a download by <paramref name="user"/>; <c>null</c> when the run has none.</summary>
  public async Task<string?> DownloadAsync(int runId, string user, CancellationToken ct = default)
  {
    var run = await RunAsync(runId, ct);
    var zip = store.ZipOf(runId);
    if (run.EvidenceSha256 is null || run.DataRemovedAt is not null || !File.Exists(zip))
    {
      return null;
    }

    await audit.RecordAsync(user, "evidence.download", $"run {runId}", run.EvidenceSha256, ct);
    return zip;
  }

  private async Task WriteOnceAsync(int runId, CancellationToken ct)
  {
    Run run;
    List<AuditEntry> entries;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      run = await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.Id == runId, ct);
      if (run.EvidenceSha256 is not null || run.EvidenceRefusal is not null)
      {
        return;
      }

      var targets = EvidenceContents.TargetsOf(run, run.Result, Repository.ToString()).ToList();
      entries = await db.AuditEntries.AsNoTracking().Where(e => targets.Contains(e.Target)).ToListAsync(ct);
    }

    var contents = EvidenceContents.Of(new EvidenceInput(
      run,
      run.Result,
      Repository.ToString(),
      FactoryVersion,
      time.GetUtcNow(),
      ReadIfThere(run.BundlePath),
      ReadIfThere(run.BundlePath + ".sha256") is { } sha ? Encoding.UTF8.GetString(sha).Trim() : null,
      ReadIfThere(run.Result?.TrajectoryPath),
      entries));
    await leaks.RequireNoneAsync("evidence bundle", contents.Files.SelectMany(TextsOf), ct);

    // The run records no bundle, so files already there are from a write that stopped before it was recorded (REQ-j3p3 AC2).
    if (store.SetAsideUnrecorded(runId, contents.Run.WrittenAt) is { } aside)
    {
      await audit.RecordAsync(Actor, "evidence.unrecorded", $"run {runId}", $"Moved aside: {Path.GetFileName(aside)}", ct);
    }

    var stored = store.Create(contents);
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      var tracked = await db.Runs.SingleAsync(r => r.Id == runId, ct);
      tracked.EvidenceSha256 = stored.Sha256;
      tracked.EvidenceWrittenAt = contents.Run.WrittenAt;
      tracked.EvidenceSize = stored.Size;
      tracked.EvidenceMissing = stored.Missing.Select(m => $"{m.Path}: {m.Reason}").ToList();
      await db.SaveChangesAsync(ct);
    }

    await audit.RecordAsync(Actor, "evidence.write", $"run {runId}", stored.Sha256, ct);
  }

  private async Task RefuseAsync(int runId, string reason, CancellationToken ct)
  {
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      var run = await db.Runs.SingleAsync(r => r.Id == runId, ct);
      run.EvidenceRefusal = reason;
      await db.SaveChangesAsync(ct);
    }

    await audit.RecordAsync(Actor, "evidence.refused", $"run {runId}", reason, ct);
  }

  private async Task<Run> RunAsync(int runId, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Runs.AsNoTracking().SingleOrDefaultAsync(r => r.Id == runId, ct) ?? throw new KeyNotFoundException($"Run {runId} does not exist");
  }

  /// <summary>The text the secret leak check reads in a file: a zip's entries, or the file itself.</summary>
  private static IEnumerable<string> TextsOf(EvidenceFile file)
  {
    if (!file.Path.EndsWith(".zip", StringComparison.Ordinal))
    {
      yield return Encoding.UTF8.GetString(file.Content);
      yield break;
    }

    using var archive = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
    foreach (var entry in archive.Entries)
    {
      using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
      yield return reader.ReadToEnd();
    }
  }

  private static byte[]? ReadIfThere(string? path) => path is not null && File.Exists(path) ? File.ReadAllBytes(path) : null;
}
