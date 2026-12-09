using System.Security.Cryptography;
using System.Text;

namespace Factory.Web.Hosting.Desktop;

/// <summary>The token of this start of the desktop backend (REQ-017 AC3): 256 random bits, never stored but in <c>backend.json</c>.</summary>
public sealed class DesktopSession
{
  private readonly byte[] _token;

  public DesktopSession(string token)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(token);
    Token = token;
    _token = Encoding.UTF8.GetBytes(token);
  }

  public string Token { get; }

  /// <summary>A new session with a fresh random token.</summary>
  public static DesktopSession Start() => new(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)));

  /// <summary>Whether <paramref name="candidate"/> is this start's token, compared in constant time.</summary>
  public bool Accepts(string candidate) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), _token);
}
