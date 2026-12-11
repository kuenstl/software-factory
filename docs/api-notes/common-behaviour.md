# Common behaviour (all clients)

- Base URLs come from `Factory:Jira|Bitbucket|GitHub|TeamCity:BaseUrl`, must be absolute `https://` (checked at startup) and may contain a context path.
- Tokens come from `ISecretProvider` by name (`jira-token`, `bitbucket-token` or `github-token`, `teamcity-token`), added by `BearerTokenHandler` per request. Each client is registered with `RedactLoggedHeaders(_ => true)`, so `IHttpClientFactory`'s request logging never writes a header value.
- 404 → `null` for reads documented to return "nothing", `KeyNotFoundException` otherwise; other errors → `ConnectorException` with the server's messages, never a token.
