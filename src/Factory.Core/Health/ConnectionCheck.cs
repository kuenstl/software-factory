namespace Factory.Core.Health;

/// <summary>
/// Extension point: one connectivity check of the health page (REQ-008 AC1). A check makes one
/// read-only call to an external system it is wired to (or looks at the agent tool on this
/// machine) and answers what it saw in one line, e.g. "signed in as factory-bot". It throws when
/// the system cannot be reached, refuses the token or answers with something unexpected; the
/// exception's message names the system and the status, never a token.
/// </summary>
/// <param name="System">What is checked, e.g. <c>Jira</c>, <c>Bitbucket</c>, <c>TeamCity</c>, <c>GitHub</c> or <c>Copilot</c>.</param>
/// <param name="Probe">The call; it must honour the token, which carries the check's timeout.</param>
public sealed record ConnectionCheck(string System, Func<CancellationToken, Task<string>> Probe);

/// <summary>How one <see cref="ConnectionCheck"/> ended.</summary>
/// <param name="Detail">What the system answered, or why the check failed.</param>
/// <param name="Milliseconds">How long the check took.</param>
public sealed record ConnectionResult(string System, bool Reachable, string Detail, long Milliseconds);
