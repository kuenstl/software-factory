namespace Factory.Core.Execution;

/// <summary>A clean per-run checkout the executor may change.</summary>
/// <param name="Path">Folder of the checkout.</param>
/// <param name="Branch">Branch the checkout is based on.</param>
/// <param name="BaseCommit">Commit the patch must apply to.</param>
public sealed record WorkspaceInfo(string Path, string Branch, string BaseCommit);
