using Factory.Core.Ports;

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
  /// <param name="files">A second commit that writes whole files on top of the patch's (REQ-qj87 AC8); <c>null</c> for none.</param>
  /// <returns>The id of the pushed commit: the last one.</returns>
  /// <exception cref="InvalidOperationException">The base branch or commit cannot be fetched, the patch does not apply, or the branch exists.</exception>
  Task<string> PushAsync(string remoteUrl, string? token, string branch, string baseBranch, string? baseCommit, string patch, string commitMessage, CancellationToken ct, FilesCommit? files = null);

  /// <summary>
  /// Adds one commit with <paramref name="patch"/> on top of <paramref name="expectedHead"/> to the existing
  /// <paramref name="branch"/> and pushes it without force (REQ-nj7d AC5, ADR-wkm7).
  /// </summary>
  /// <returns>The id of the pushed commit.</returns>
  /// <exception cref="InvalidOperationException">The branch cannot be fetched, is no longer at <paramref name="expectedHead"/>, the patch does not apply, or the push is refused.</exception>
  Task<string> PushCommitAsync(string remoteUrl, string? token, string branch, string expectedHead, string patch, string commitMessage, CancellationToken ct);
}
