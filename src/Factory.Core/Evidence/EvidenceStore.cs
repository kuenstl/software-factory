using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Factory.Core.Evidence;

/// <summary>A stored evidence bundle: its zip, the zip's SHA-256 and size, and the files the run did not produce.</summary>
public sealed record StoredEvidence(string ZipPath, string Sha256, long Size, IReadOnlyList<MissingEvidence> Missing);

/// <summary>The result of checking a stored evidence bundle (REQ-j3p3 AC7).</summary>
/// <param name="Mismatches">What no longer matches: the zip, its checksum file or files inside it; empty when intact.</param>
public sealed record EvidenceCheck(IReadOnlyList<string> Mismatches)
{
  public bool Intact => Mismatches.Count == 0;
}

/// <summary>
/// Writes, seals and checks evidence bundles under one root folder (REQ-j3p3, ADR-gs3c):
/// <c>run-&lt;id&gt;-evidence.zip</c> with a <c>manifest.json</c> of every file's SHA-256, and
/// <c>run-&lt;id&gt;-evidence.zip.sha256</c>. A run's evidence bundle is written once.
/// </summary>
public sealed class EvidenceStore(string root)
{
  public string Root { get; } = Path.GetFullPath(root);

  /// <summary>The zip of a run's evidence bundle, whether or not it exists.</summary>
  public string ZipOf(int runId) => Path.Combine(Root, $"run-{runId}-evidence.zip");

  /// <summary>The download name of a run's evidence bundle.</summary>
  public static string FileNameOf(int runId) => $"run-{runId}-evidence.zip";

  /// <summary>Removes a run's evidence bundle, its checksum file and any files set aside as unrecorded (REQ-h8t7).</summary>
  /// <returns>The bytes removed; 0 when the run has no bundle.</returns>
  public long Remove(int runId)
  {
    if (!Directory.Exists(Root))
    {
      return 0;
    }

    long bytes = 0;
    foreach (var file in Directory.EnumerateFiles(Root, FileNameOf(runId) + "*").ToList())
    {
      bytes += new FileInfo(file).Length;
      File.Delete(file);
    }

    return bytes;
  }

  /// <summary>
  /// Moves aside the files of a run's evidence bundle whose write was interrupted before the run recorded it
  /// (REQ-j3p3 AC2): <c>run-&lt;id&gt;-evidence.zip.unrecorded-&lt;time&gt;</c> and its checksum file. Only for a run
  /// without a recorded SHA-256; a recorded bundle is never moved or rewritten.
  /// </summary>
  /// <returns>The zip's new path, or <c>null</c> when there was nothing to move.</returns>
  public string? SetAsideUnrecorded(int runId, DateTimeOffset at)
  {
    var zip = ZipOf(runId);
    var suffix = ".unrecorded-" + at.UtcDateTime.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture);
    string? moved = null;
    if (File.Exists(zip))
    {
      moved = zip + suffix;
      File.Move(zip, moved);
    }

    if (File.Exists(zip + ".sha256"))
    {
      File.Move(zip + ".sha256", zip + ".sha256" + suffix);
      moved ??= zip + ".sha256" + suffix;
    }

    return moved;
  }

  /// <summary>
  /// Writes the zip with its manifest, then its checksum file; readable by the factory's account only (QUAL-010). On
  /// Unix the files are created 0600; on Windows they inherit the ACL of the data directory, which server hosting
  /// restricts (install.ps1) and the desktop app keeps under the user's own %LOCALAPPDATA%.
  /// </summary>
  /// <exception cref="InvalidOperationException">The run already has an evidence bundle.</exception>
  public StoredEvidence Create(EvidenceContents contents)
  {
    var runId = contents.Run.RunId;
    var zip = ZipOf(runId);
    if (File.Exists(zip) || File.Exists(zip + ".sha256"))
    {
      throw new InvalidOperationException($"Run {runId} already has an evidence bundle; evidence bundles are never rewritten");
    }

    Directory.CreateDirectory(Root);
    var staging = zip + ".staging";
    File.Delete(staging);
    try
    {
      using (var stream = new FileStream(staging, Restricted(FileMode.CreateNew)))
      using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
      {
        foreach (var file in contents.Files)
        {
          Add(archive, file.Path, file.Content, contents.Run.WrittenAt);
        }

        Add(archive, EvidenceContents.Manifest, JsonSerializer.SerializeToUtf8Bytes(ManifestOf(contents), EvidenceContents.Json), contents.Run.WrittenAt);
      }

      File.Move(staging, zip);
    }
    finally
    {
      File.Delete(staging);
    }

    var hash = Sha256Of(zip);
    using (var writer = new StreamWriter(new FileStream(zip + ".sha256", Restricted(FileMode.CreateNew))))
    {
      writer.Write(hash + "\n");
    }

    return new StoredEvidence(zip, hash, new FileInfo(zip).Length, contents.Missing);
  }

  /// <summary>
  /// Checks a run's evidence bundle: the zip against <paramref name="recordedSha256"/> and its checksum file, and every
  /// file in it against <c>manifest.json</c> (REQ-j3p3 AC7). Never changes anything.
  /// </summary>
  public EvidenceCheck Check(int runId, string recordedSha256)
  {
    var zip = ZipOf(runId);
    var name = Path.GetFileName(zip);
    if (!File.Exists(zip))
    {
      return new([$"{name} (no longer there)"]);
    }

    var mismatches = new List<string>();
    var hash = Sha256Of(zip);
    if (!string.Equals(hash, recordedSha256, StringComparison.Ordinal))
    {
      mismatches.Add(name);
    }

    var checksum = zip + ".sha256";
    if (!File.Exists(checksum) || !string.Equals(File.ReadAllText(checksum).Trim(), recordedSha256, StringComparison.Ordinal))
    {
      mismatches.Add(Path.GetFileName(checksum));
    }

    mismatches.AddRange(CheckFiles(zip));
    return new(mismatches);
  }

  private static List<string> CheckFiles(string zip)
  {
    try
    {
      using var archive = ZipFile.OpenRead(zip);
      var manifestEntry = archive.GetEntry(EvidenceContents.Manifest);
      if (manifestEntry is null)
      {
        return [EvidenceContents.Manifest];
      }

      Manifest manifest;
      using (var stream = manifestEntry.Open())
      {
        manifest = JsonSerializer.Deserialize<Manifest>(stream, EvidenceContents.Json) ?? throw new JsonException("empty manifest");
      }

      var listed = manifest.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
      var mismatches = new List<string>();
      foreach (var entry in archive.Entries.Where(e => e.FullName != EvidenceContents.Manifest))
      {
        using var stream = entry.Open();
        if (!listed.Remove(entry.FullName, out var expected) || !string.Equals(Convert.ToHexStringLower(SHA256.HashData(stream)), expected.Sha256, StringComparison.Ordinal))
        {
          mismatches.Add(entry.FullName);
        }
      }

      mismatches.AddRange(listed.Keys.Select(path => $"{path} (no longer there)"));
      return mismatches;
    }
    catch (Exception e) when (e is InvalidDataException or JsonException or IOException)
    {
      return [EvidenceContents.Manifest];
    }
  }

  private static Manifest ManifestOf(EvidenceContents contents) => new(
    contents.Run,
    contents.Files.Select(f => new ManifestFile(f.Path, f.Content.LongLength, Convert.ToHexStringLower(SHA256.HashData(f.Content)), f.Untrusted)).ToList(),
    contents.Missing);

  private static void Add(ZipArchive archive, string path, byte[] content, DateTimeOffset at)
  {
    var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
    entry.LastWriteTime = at;
    using var stream = entry.Open();
    stream.Write(content);
  }

  private static FileStreamOptions Restricted(FileMode mode)
  {
    var options = new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite };
    if (!OperatingSystem.IsWindows())
    {
      options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    }

    return options;
  }

  private static string Sha256Of(string path)
  {
    using var stream = File.OpenRead(path);
    return Convert.ToHexStringLower(SHA256.HashData(stream));
  }

  /// <summary><c>manifest.json</c>: the run, every other file with its size and SHA-256, and what is missing.</summary>
  private sealed record Manifest(EvidenceRun Run, IReadOnlyList<ManifestFile> Files, IReadOnlyList<MissingEvidence> Missing);

  /// <param name="Untrusted">Text an agent, a ticket or a repository wrote (QUAL-004).</param>
  private sealed record ManifestFile(string Path, long Size, string Sha256, bool Untrusted);
}
