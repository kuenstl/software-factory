namespace Factory.Core.Health;

/// <summary>Where a token stands against its expiry date (REQ-008 AC2).</summary>
public enum TokenState
{
  /// <summary>No expiry date was recorded for the token.</summary>
  Unknown,

  /// <summary>More than <see cref="TokenExpiry.WarningDays"/> days left.</summary>
  Valid,

  /// <summary>It expires within <see cref="TokenExpiry.WarningDays"/> days: renew it before then.</summary>
  ExpiresSoon,

  /// <summary>The expiry date has passed.</summary>
  Expired,

  /// <summary>The token is not stored at all.</summary>
  Missing,
}

/// <summary>
/// A token the orchestrator uses and the date it expires, as recorded when it was stored
/// (<c>secrets set &lt;name&gt; &lt;yyyy-MM-dd&gt;</c>, ADR-0078). Never the token itself.
/// </summary>
/// <param name="Secret">The secret's name, e.g. <c>jira-token</c>.</param>
/// <param name="For">The system that uses it, e.g. <c>Jira</c>.</param>
/// <param name="Stored">Whether the secret is stored.</param>
/// <param name="ExpiresOn">The last day the token works; <c>null</c> when no date was recorded.</param>
/// <param name="Required">False for a token real mode can do without (the Copilot token, a GitHub token next to the GitHub CLI's sign-in).</param>
public sealed record TokenExpiry(string Secret, string For, bool Stored, DateOnly? ExpiresOn, bool Required = true)
{
  /// <summary>The health page and the overview warn this many days before a token expires (REQ-008 AC2).</summary>
  public const int WarningDays = 14;

  /// <summary>Days from <paramref name="today"/> to the expiry date; negative once it has passed.</summary>
  public int? DaysLeft(DateOnly today) => ExpiresOn is { } on ? on.DayNumber - today.DayNumber : null;

  /// <summary>
  /// The state on <paramref name="today"/>. A token expiring on <paramref name="today"/> still works today;
  /// one expiring in <see cref="WarningDays"/> days or fewer is <see cref="TokenState.ExpiresSoon"/>.
  /// </summary>
  public TokenState StateOn(DateOnly today) => DaysLeft(today) switch
  {
    _ when !Stored => Required ? TokenState.Missing : TokenState.Unknown,
    null => TokenState.Unknown,
    < 0 => TokenState.Expired,
    <= WarningDays => TokenState.ExpiresSoon,
    _ => TokenState.Valid,
  };

  /// <summary>Whether a person must act: the token expires soon or has expired.</summary>
  public bool NeedsRenewal(DateOnly today) => StateOn(today) is TokenState.ExpiresSoon or TokenState.Expired;
}
