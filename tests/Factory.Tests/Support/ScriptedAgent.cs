using Factory.Executors.Copilot;

namespace Factory.Tests.Support;

/// <summary>An agent runtime that runs a script instead of a model, for executor tests.</summary>
public sealed class ScriptedAgent(Func<AgentRequest, IAgentHost, CancellationToken, Task> script) : IAgentRuntime
{
  public AgentRequest? Request { get; private set; }

  public List<(ToolRequest Request, ToolDecision Decision)> Decisions { get; } = [];

  public Task RunAsync(AgentRequest request, IAgentHost host, CancellationToken ct)
  {
    Request = request;
    return script(request, new Recording(host, Decisions), ct);
  }

  /// <summary>Asks the host first and only then touches the file, as a real runtime must.</summary>
  public static async Task WriteAsync(AgentRequest request, IAgentHost host, string path, string content)
  {
    if (host.Decide(new ToolRequest(ToolKind.Write, "write", Path: path)).Allowed)
    {
      var full = Path.GetFullPath(path, request.WorkspacePath);
      Directory.CreateDirectory(Path.GetDirectoryName(full)!);
      await File.WriteAllTextAsync(full, content);
    }
  }

  private sealed class Recording(IAgentHost inner, List<(ToolRequest, ToolDecision)> decisions) : IAgentHost
  {
    public ToolDecision Decide(ToolRequest request)
    {
      var decision = inner.Decide(request);
      decisions.Add((request, decision));
      return decision;
    }

    public void ReportUsage(long inputTokens, long outputTokens, double premiumRequests) => inner.ReportUsage(inputTokens, outputTokens, premiumRequests);

    public void Record(string kind, string text) => inner.Record(kind, text);
  }
}

/// <summary>A local git repository holding samples/demo-repo, the executor's source repository.</summary>
public sealed class DemoSourceRepository : IAsyncDisposable
{
  private readonly TempDirectory _temp = new();

  private DemoSourceRepository()
  {
  }

  public string Path => System.IO.Path.Combine(_temp.Path, "source");

  public string Workspace(string name = "run") => System.IO.Path.Combine(_temp.Path, "workspaces", name);

  public string BaseCommit { get; private set; } = "";

  public static async Task<DemoSourceRepository> CreateAsync()
  {
    var repo = new DemoSourceRepository();
    Directory.CreateDirectory(repo.Path);
    Git.CopyDemoRepo(repo.Path);
    await Git.RunAsync(repo.Path, "init", "--quiet");
    await Git.RunAsync(repo.Path, "add", "-A");
    await Git.RunAsync(repo.Path, "-c", "user.name=seed", "-c", "user.email=seed@localhost", "commit", "--quiet", "-m", "demo repo");
    var (_, head) = await Git.RunAsync(repo.Path, "rev-parse", "HEAD");
    repo.BaseCommit = head.Trim();
    return repo;
  }

  public ValueTask DisposeAsync()
  {
    _temp.Dispose();
    return ValueTask.CompletedTask;
  }
}
