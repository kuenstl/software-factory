namespace Factory.Core.Execution;

/// <summary>Where an executor works on one run.</summary>
/// <param name="Path">Folder of the per-run checkout; must not exist yet or be empty.</param>
/// <param name="Branch">Branch the checkout is based on.</param>
/// <param name="BaseCommit">Commit the patch must apply to.</param>
/// <param name="SourceRepository">
/// A local git repository (path or <c>file://</c> URL) the orchestrator keeps in sync with
/// Bitbucket. Executors clone from it and never contact Bitbucket, so they need no token (ADR-0010).
/// </param>
public sealed record WorkspaceInfo(string Path, string Branch, string BaseCommit, string SourceRepository = "");
