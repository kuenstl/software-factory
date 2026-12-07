namespace Factory.Core.Secrets;

/// <summary>The name of a secret no outbound write may contain, e.g. <c>bitbucket-token</c>.</summary>
public sealed record GuardedSecret(string Name);

/// <summary>An outbound write would have sent one of the factory's own secrets; nothing was sent.</summary>
public sealed class SecretLeakException(string secretName, string where)
  : Exception($"The {where} contains the value of the secret '{secretName}'; it was not sent")
{
  public string SecretName { get; } = secretName;
}

/// <summary>
/// Stops the factory from publishing its own tokens (QUAL-005, ADR-0018). Code an agent wrote runs as
/// the orchestrator's account and can read what that account can; the patch, the run report and
/// every text the factory writes to Jira, Bitbucket or TeamCity are its way out. Before such a
/// write, the <see cref="Outbound.OutboundWriter"/> checks the text for the current value of every
/// guarded secret, as written and Base64-encoded. It catches a token copied as it is, not one an
/// attacker disguised; the real boundary is running agent code under another account (RISK-001).
/// </summary>
public sealed class SecretLeakCheck(IEnumerable<ISecretProvider> providers, IEnumerable<GuardedSecret> secrets)
{
  /// <summary>Shorter values are not looked for: they would match ordinary text.</summary>
  public const int MinimumLength = 8;

  private readonly ISecretProvider? _provider = providers.LastOrDefault();
  private readonly IReadOnlyList<string> _names = secrets.Select(s => s.Name).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();

  /// <summary>The secrets this check looks for, by name.</summary>
  public IReadOnlyList<string> Names => _names;

  /// <exception cref="SecretLeakException">A text contains a guarded secret.</exception>
  public async Task RequireNoneAsync(string where, IEnumerable<string?> texts, CancellationToken ct = default)
  {
    if (_provider is null || _names.Count == 0)
    {
      return;
    }

    var outgoing = texts.Where(t => !string.IsNullOrEmpty(t)).Select(t => t!).ToList();
    if (outgoing.Count == 0)
    {
      return;
    }

    foreach (var name in _names)
    {
      string value;
      try
      {
        value = await _provider.GetSecretAsync(name, ct);
      }
      catch (SecretNotFoundException)
      {
        continue; // not configured on this host
      }

      if (value.Length < MinimumLength)
      {
        continue;
      }

      var encoded = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value)).TrimEnd('=');
      if (outgoing.Any(t => t.Contains(value, StringComparison.Ordinal) || t.Contains(encoded, StringComparison.Ordinal)))
      {
        throw new SecretLeakException(name, where);
      }
    }
  }
}
