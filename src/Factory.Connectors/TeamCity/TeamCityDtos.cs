namespace Factory.Connectors.TeamCity;

// Wire shapes of the TeamCity REST API, only the fields the factory reads.
// Source: TeamCity REST API reference 2026.2 (docs/api-notes/teamcity.md).

internal sealed record TeamCityBuild(long Id, string? BuildTypeId, string? BranchName, string? State, string? Status, string? StatusText);

internal sealed record TeamCityBuildTypeRef(string Id);

internal sealed record TeamCityBuildType(string Id, string? Name, bool? Paused);

internal sealed record TeamCityProperty(string Name, string Value, TeamCityPropertyType? Type = null);

/// <summary><c>{"rawValue": "password"}</c> marks a password parameter (typed-parameters, start-and-cancel-builds).</summary>
internal sealed record TeamCityPropertyType(string RawValue);

internal sealed record TeamCityProperties(List<TeamCityProperty> Property);

internal sealed record TeamCityQueueRequest(TeamCityBuildTypeRef BuildType, string BranchName, TeamCityProperties Properties);

internal sealed record TeamCityHref(string? Href);

internal sealed record TeamCityBuildCancelRequest(string Comment, bool ReaddIntoQueue);

internal sealed record TeamCityFile(string Name, string? FullName, long? Size, TeamCityHref? Content, TeamCityHref? Children);

internal sealed record TeamCityFiles(int? Count, List<TeamCityFile>? File);
