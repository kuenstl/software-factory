using System.IO.Compression;
using System.Security.Cryptography;
using Factory.Core.Configuration;

namespace Factory.Core.Bundles;

/// <summary>A bundle as stored: its folder, its zip and the zip's SHA-256.</summary>
public sealed record StoredBundle(ContextBundle Bundle, string ZipPath, string Sha256);

/// <summary>Building a bundle was refused; nothing was stored.</summary>
public sealed class InvalidBundleException(int runId, IReadOnlyList<string> problems)
  : Exception($"The bundle of run {runId} is invalid: " + string.Join("; ", problems))
{
  public IReadOnlyList<string> Problems { get; } = problems;
}

/// <summary>
/// Builds, validates, stores and replays bundles under one root folder
/// (REQ-011): <c>run-&lt;id&gt;/</c>, <c>run-&lt;id&gt;.zip</c> and
/// <c>run-&lt;id&gt;.zip.sha256</c>. A run's bundle is built once.
/// </summary>
public sealed class BundleStore(string root)
{
  public string Root { get; } = Path.GetFullPath(root);

  /// <summary>Builds the bundle of a run in a staging folder, validates it and only then stores it.</summary>
  /// <param name="hiddenScenarios">The ticket's hidden scenarios, used only to check they are absent.</param>
  /// <exception cref="InvalidOperationException">The run already has a bundle.</exception>
  /// <exception cref="InvalidBundleException">The bundle failed validation.</exception>
  public StoredBundle Create(BundleRequest request, FactoryConfig config, IEnumerable<string> hiddenScenarios)
  {
    var folder = FolderOf(request.RunId);
    var zip = ZipOf(request.RunId);
    if (Directory.Exists(folder) || File.Exists(zip))
    {
      throw new InvalidOperationException($"Run {request.RunId} already has a bundle; bundles are never rebuilt");
    }

    var staging = Path.Combine(Root, ".staging", $"run-{request.RunId}");
    DeleteIfExists(staging);
    Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
    try
    {
      var built = BundleBuilder.Write(staging, request, config);
      var problems = BundleValidator.Validate(staging, built.Manifest, hiddenScenarios);
      if (problems.Count > 0)
      {
        throw new InvalidBundleException(request.RunId, problems);
      }

      Directory.Move(staging, folder);
      ZipFile.CreateFromDirectory(folder, zip);
      var hash = Sha256Of(zip);
      File.WriteAllText(zip + ".sha256", hash + "\n");
      return new StoredBundle(built with { Directory = folder }, zip, hash);
    }
    finally
    {
      DeleteIfExists(staging);
    }
  }

  /// <summary>
  /// Extracts the stored zip of a run into a fresh replay folder after
  /// checking it against the SHA-256 recorded when it was built.
  /// </summary>
  /// <exception cref="KeyNotFoundException">The run has no stored bundle.</exception>
  /// <exception cref="InvalidDataException">The zip does not match its checksum.</exception>
  public ContextBundle LoadForReplay(int runId)
  {
    var zip = ZipOf(runId);
    var checksum = zip + ".sha256";
    if (!File.Exists(zip) || !File.Exists(checksum))
    {
      throw new KeyNotFoundException($"Run {runId} has no stored bundle");
    }

    if (!string.Equals(File.ReadAllText(checksum).Trim(), Sha256Of(zip), StringComparison.Ordinal))
    {
      throw new InvalidDataException($"The bundle of run {runId} does not match its checksum; it was changed after it was built");
    }

    var replay = Path.Combine(Root, "replays", $"run-{runId}");
    DeleteIfExists(replay);
    ZipFile.ExtractToDirectory(zip, replay);
    return BundleFiles.Read(replay);
  }

  public string FolderOf(int runId) => Path.Combine(Root, $"run-{runId}");

  public string ZipOf(int runId) => Path.Combine(Root, $"run-{runId}.zip");

  private static string Sha256Of(string file)
  {
    using var stream = File.OpenRead(file);
    return Convert.ToHexStringLower(SHA256.HashData(stream));
  }

  private static void DeleteIfExists(string folder)
  {
    if (Directory.Exists(folder))
    {
      Directory.Delete(folder, recursive: true);
    }
  }
}
