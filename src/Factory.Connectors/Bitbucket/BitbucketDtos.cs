namespace Factory.Connectors.Bitbucket;

// Wire shapes of Bitbucket DC REST API (latest = 1.0), only the fields the factory reads.
// Source: Bitbucket Data Center 10.5 OpenAPI spec (docs/api-notes/bitbucket.md).

internal sealed record BitbucketPage<T>(List<T> Values, bool IsLastPage, int? NextPageStart);

internal sealed record BitbucketBranch(string Id, string DisplayId, string? LatestCommit);

internal sealed record BitbucketUser(string? Name);

internal sealed record BitbucketRepository(string? Slug, string? Name, BitbucketProjectKey? Project);

internal sealed record BitbucketProjectKey(string? Key);

internal sealed record BitbucketParticipant(BitbucketUser? User);

internal sealed record BitbucketProjectRef(string Key);

internal sealed record BitbucketRepositoryRef(string Slug, BitbucketProjectRef Project);

internal sealed record BitbucketRef(string Id, string? DisplayId = null, BitbucketRepositoryRef? Repository = null);

internal sealed record BitbucketPullRequest(
  int Id,
  string Title,
  string? Description,
  string State,
  BitbucketRef FromRef,
  BitbucketRef ToRef,
  BitbucketParticipant? Author,
  long CreatedDate);

internal sealed record BitbucketNewPullRequest(string Title, string Description, BitbucketRef FromRef, BitbucketRef ToRef);

internal sealed record BitbucketAnchor(string Path, int Line, string LineType, string FileType);

internal sealed record BitbucketNewComment(string Text, BitbucketAnchor? Anchor);

internal sealed record BitbucketComment(long Id, string Text, BitbucketUser? Author, long CreatedDate);
