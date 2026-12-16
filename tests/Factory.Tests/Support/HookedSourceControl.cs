using Factory.Core.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Support;

/// <summary>
/// The demo source control with hooks a test runs once at a set point, e.g. to withdraw a plan's approval while the
/// night runner lists the open pull requests (ADR-p72h). Each hook runs once and is then cleared.
/// </summary>
public sealed class HookedSourceControl(ISourceControl inner) : ISourceControl
{
  /// <summary>Runs before the next list of open pull requests.</summary>
  public Func<Task>? BeforeListPullRequests { get; set; }

  /// <summary>Runs before the next pull request is created.</summary>
  public Func<Task>? BeforeCreatePullRequest { get; set; }

  /// <summary>Wraps the app's source control, so <see cref="DemoApp.ExtraServices"/> can use it.</summary>
  public static void Wrap(IServiceCollection services, Action<HookedSourceControl> created)
  {
    var registered = services.Last(d => d.ServiceType == typeof(ISourceControl));
    services.AddSingleton<ISourceControl>(sp =>
    {
      var hooked = new HookedSourceControl((ISourceControl)registered.ImplementationFactory!(sp));
      created(hooked);
      return hooked;
    });
  }

  public Task<IReadOnlyList<Branch>> ListBranchesAsync(RepositoryRef repo, CancellationToken ct = default) => inner.ListBranchesAsync(repo, ct);

  public Task<Branch> PushBranchAsync(RepositoryRef repo, string branch, string baseBranch, string patch, string commitMessage, string? baseCommit = null, FilesCommit? files = null, CancellationToken ct = default) =>
    inner.PushBranchAsync(repo, branch, baseBranch, patch, commitMessage, baseCommit, files, ct);

  public Task<Branch> PushCommitAsync(RepositoryRef repo, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct = default) =>
    inner.PushCommitAsync(repo, branch, expectedHead, patch, commitMessage, ct);

  public async Task<IReadOnlyList<PullRequest>> ListPullRequestsAsync(RepositoryRef repo, CancellationToken ct = default)
  {
    await RunOnceAsync(() => BeforeListPullRequests, () => BeforeListPullRequests = null);
    return await inner.ListPullRequestsAsync(repo, ct);
  }

  public Task<PullRequest?> GetPullRequestAsync(RepositoryRef repo, int id, CancellationToken ct = default) => inner.GetPullRequestAsync(repo, id, ct);

  public async Task<PullRequest> CreatePullRequestAsync(RepositoryRef repo, NewPullRequest pullRequest, CancellationToken ct = default)
  {
    await RunOnceAsync(() => BeforeCreatePullRequest, () => BeforeCreatePullRequest = null);
    return await inner.CreatePullRequestAsync(repo, pullRequest, ct);
  }

  public Task<string> GetPullRequestDiffAsync(RepositoryRef repo, int id, CancellationToken ct = default) => inner.GetPullRequestDiffAsync(repo, id, ct);

  public Task<PullRequestComment> AddPullRequestCommentAsync(RepositoryRef repo, int id, string text, CommentAnchor? anchor, CancellationToken ct = default) =>
    inner.AddPullRequestCommentAsync(repo, id, text, anchor, ct);

  private static async Task RunOnceAsync(Func<Func<Task>?> get, Action clear)
  {
    if (get() is { } hook)
    {
      clear();
      await hook();
    }
  }
}
