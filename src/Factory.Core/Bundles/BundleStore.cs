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
/// <c>run-&lt;id&gt;.zip.sha256</c>, and the same with <c>-critic-&lt;round&gt;</c> for a critic round (REQ-mj26).
/// A bundle is built once.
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
    var name = NameOf(request.RunId, request.Critic?.Round);
    var folder = Path.Combine(Root, name);
    var zip = Path.Combine(Root, name + ".zip");
    if (Directory.Exists(folder) || File.Exists(zip))
    {
      throw new InvalidOperationException(request.Critic is { } critic
        ? $"Run {request.RunId} already has a bundle for critic round {critic.Round}; bundles are never rebuilt"
        : $"Run {request.RunId} already has a bundle; bundles are never rebuilt");
    }

    var staging = Path.Combine(Root, ".staging", name);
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

  /// <summary>
  /// Removes everything stored for a run: its bundle, the bundles of its critic rounds and a replay, each with its
  /// zip and checksum (REQ-h8t7). A run without a bundle removes nothing.
  /// </summary>
  /// <returns>The bytes removed.</returns>
  public long Remove(int runId)
  {
    if (!Directory.Exists(Root))
    {
      return 0;
    }

    var name = NameOf(runId);
    long bytes = 0;
    // "run-7" and "run-7-critic-1", never "run-70".
    foreach (var folder in Directory.EnumerateDirectories(Root, name + "*").Where(f => IsOf(name, Path.GetFileName(f))).Append(Path.Combine(Root, "replays", name)).ToList())
    {
      if (Directory.Exists(folder))
      {
        bytes += new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        DeleteIfExists(folder);
      }
    }

    foreach (var file in Directory.EnumerateFiles(Root, name + "*.zip*").Where(f => IsOf(name, Path.GetFileName(f).Split(".zip")[0])).ToList())
    {
      bytes += new FileInfo(file).Length;
      File.Delete(file);
    }

    return bytes;
  }

  private static bool IsOf(string name, string entry) =>
    entry == name || (entry.StartsWith(name + "-critic-", StringComparison.Ordinal) && int.TryParse(entry[(name.Length + 8)..], out _));

  public string FolderOf(int runId) => Path.Combine(Root, $"run-{runId}");

  /// <summary>A run's bundle <c>run-&lt;id&gt;</c>, or that of a critic round <c>run-&lt;id&gt;-critic-&lt;round&gt;</c> (REQ-mj26 business rules).</summary>
  public static string NameOf(int runId, int? criticRound = null) => criticRound is { } round ? $"run-{runId}-critic-{round}" : $"run-{runId}";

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
