namespace Factory.Tests.Support;

/// <summary>A local bare git remote that holds samples/demo-repo on <c>main</c>, standing in for Bitbucket.</summary>
public sealed class DemoRemote
{
  private readonly string _seed;

  private DemoRemote(string path, string seed)
  {
    Path = path;
    _seed = seed;
  }

  /// <summary>The bare repository, usable as a remote URL.</summary>
  public string Path { get; }

  public static async Task<DemoRemote> CreateAsync(string parent)
  {
    var remote = new DemoRemote(System.IO.Path.Combine(parent, "remote.git"), System.IO.Path.Combine(parent, "seed"));
    Directory.CreateDirectory(remote._seed);
    Git.CopyDemoRepo(remote._seed);
    await Git.RunAsync(parent, "init", "--quiet", "--bare", remote.Path);
    await Git.RunAsync(remote._seed, "init", "--quiet");
    await remote.CommitAsync("demo repo");
    return remote;
  }

  /// <summary>Writes <paramref name="file"/> on <c>main</c> and pushes it, as a teammate would.</summary>
  public async Task<string> CommitFileAsync(string file, string content)
  {
    var path = System.IO.Path.Combine(_seed, file);
    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, content);
    return await CommitAsync($"change {file}");
  }

  public async Task<string> HeadAsync() => (await Git.RunAsync(Path, "rev-parse", "refs/heads/main")).Output.Trim();

  private async Task<string> CommitAsync(string message)
  {
    await Git.RunAsync(_seed, "add", "-A");
    await Git.RunAsync(_seed, "-c", "user.name=seed", "-c", "user.email=seed@localhost", "commit", "--quiet", "-m", message);
    await Git.RunAsync(_seed, "push", "--quiet", Path, "HEAD:refs/heads/main");
    return await HeadAsync();
  }
}
