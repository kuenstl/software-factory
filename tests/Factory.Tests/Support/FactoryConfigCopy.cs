using Factory.Core.Configuration;

namespace Factory.Tests.Support;

/// <summary>A private copy of this repository's <c>factory/</c> folder that a test may break.</summary>
public sealed class FactoryConfigCopy : IDisposable
{
  private readonly TempDirectory _temp = new();

  public FactoryConfigCopy()
  {
    Directory = System.IO.Path.Combine(_temp.Path, "factory");
    Copy(RepositoryRoot.Combine("factory"), Directory);
  }

  public string Directory { get; }

  public string PathOf(string relative) => System.IO.Path.Combine(Directory, relative);

  public string Read(string relative) => File.ReadAllText(PathOf(relative));

  public void Write(string relative, string content) => File.WriteAllText(PathOf(relative), content);

  /// <summary>Replaces text that must exist in the file, so a test cannot silently edit nothing.</summary>
  /// <summary>Gives the first risk zone, and only that one, the unknown tier <c>critical</c>: one problem in zone 1.</summary>
  public void BreakFirstZoneTier() =>
    Replace("risk-zones.yaml", "tier: high\n    reason: Build,", "tier: critical\n    reason: Build,");

  public void Replace(string relative, string oldText, string newText)
  {
    var content = Read(relative);
    if (!content.Contains(oldText, StringComparison.Ordinal))
    {
      throw new InvalidOperationException($"{relative} does not contain '{oldText}'");
    }

    Write(relative, content.Replace(oldText, newText, StringComparison.Ordinal));
  }

  public Task<ConfigLoadResult> LoadAsync() => new FactoryConfigLoader(new FixedVersion()).LoadAsync(Directory);

  public void Dispose() => _temp.Dispose();

  private static void Copy(string source, string target)
  {
    foreach (var file in System.IO.Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
      var destination = System.IO.Path.Combine(target, System.IO.Path.GetRelativePath(source, file));
      System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
      File.Copy(file, destination);
    }
  }
}

/// <summary>A configuration version that does not depend on git.</summary>
public sealed class FixedVersion(string version = FixedVersion.Commit) : IConfigVersionSource
{
  public const string Commit = "0123456789abcdef0123456789abcdef01234567";

  public Task<string> GetVersionAsync(string directory, CancellationToken ct = default) => Task.FromResult(version);
}
