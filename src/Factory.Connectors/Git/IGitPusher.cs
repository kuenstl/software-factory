namespace Factory.Connectors.Git;

/// <summary>
/// Extension point: puts one commit with a patch on a new branch of a remote
/// repository. Neither Bitbucket's nor GitHub's REST API creates a commit from a patch, so
/// the orchestrator pushes with git (docs/api-notes/bitbucket.md).
/// </summary>
public interface IGitPusher
{
  /// <param name="remoteUrl">The clone URL, e.g. <c>https://bitbucket.example.com/scm/acme/thermostat.git</c>.</param>
  /// <param name="token">Sent as <c>Authorization</c> header to HTTPS remotes; never placed on a command line or in a message.</param>
  /// <param name="baseCommit">
  /// The commit the patch was verified on (ADR-0018). The commit is made on top of it, not on the
  /// branch's current tip; <c>null</c> uses the tip.
  /// </param>
  /// <returns>The id of the pushed commit.</returns>
  /// <exception cref="InvalidOperationException">The base branch or commit cannot be fetched, the patch does not apply, or the branch exists.</exception>
  Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string? baseCommit, string patch, string commitMessage, CancellationToken ct);
}
