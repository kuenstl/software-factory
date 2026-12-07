using System.Security.Cryptography;

namespace Factory.Core.Execution;

/// <summary>A link a build agent downloads a bundle from, once, before it expires (REQ-014 AC2).</summary>
/// <param name="Token">The secret part of the URL; only its hash is kept.</param>
public sealed record BundleLink(string Token, DateTimeOffset ExpiresAt);

/// <summary>A redeemed link: the bundle zip and the run it belongs to.</summary>
public sealed record RedeemedBundle(int RunId, byte[] Zip);

/// <summary>
/// One-time, short-lived bundle links (REQ-014 AC2). A token is 32 random bytes;
/// only its SHA-256 is stored, so a memory dump of the store holds no usable link.
/// A link works once and only until it expires. In memory: links do not survive a
/// restart, which is fine for a link that lives minutes.
/// </summary>
public sealed class BundleLinks(TimeProvider time)
{
  private readonly object _gate = new();
  private readonly Dictionary<string, (RedeemedBundle Bundle, DateTimeOffset ExpiresAt)> _links = new(StringComparer.Ordinal);

  public BundleLink Issue(int runId, byte[] zip, TimeSpan lifetime)
  {
    var token = Base64Url(RandomNumberGenerator.GetBytes(32));
    var expires = time.GetUtcNow() + lifetime;
    lock (_gate)
    {
      RemoveExpired();
      _links[Hash(token)] = (new RedeemedBundle(runId, zip), expires);
    }

    return new BundleLink(token, expires);
  }

  /// <returns>The bundle, or <c>null</c> when the token is unknown, used or expired.</returns>
  public RedeemedBundle? Redeem(string token)
  {
    lock (_gate)
    {
      var key = Hash(token);
      if (!_links.Remove(key, out var link))
      {
        return null;
      }

      return link.ExpiresAt > time.GetUtcNow() ? link.Bundle : null;
    }
  }

  /// <summary>Ends a link before it is used, e.g. when its run was stopped (REQ-014 AC13).</summary>
  public void Revoke(string token)
  {
    lock (_gate)
    {
      _links.Remove(Hash(token));
    }
  }

  /// <summary>Links not yet used or expired, for tests and the health page.</summary>
  public int Open
  {
    get
    {
      lock (_gate)
      {
        RemoveExpired();
        return _links.Count;
      }
    }
  }

  private void RemoveExpired()
  {
    var now = time.GetUtcNow();
    foreach (var key in _links.Where(l => l.Value.ExpiresAt <= now).Select(l => l.Key).ToList())
    {
      _links.Remove(key);
    }
  }

  private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

  private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
