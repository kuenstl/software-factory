using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Factory.Core.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace Factory.Web.Hosting;

/// <summary>
/// <c>Factory:Secrets=Protected</c> (QUAL-005, ADR-0030): each token is a file
/// <c>&lt;DataDirectory&gt;/secrets/&lt;name&gt;.secret</c>, encrypted with ASP.NET Core Data Protection.
/// Its key ring lives in <c>&lt;DataDirectory&gt;/keys</c>; on Windows the keys are encrypted with DPAPI
/// for the signed-in user, so another user, or a copy of the folder, cannot decrypt them. On Linux and
/// macOS the keys are not encrypted at rest and only the folders' mode 0700 protects them.
/// </summary>
public sealed partial class ProtectedSecretStore(string directory, IDataProtectionProvider provider) : ISecretProvider
{
  /// <summary>The Data Protection application name: keys are shared only with code that names it.</summary>
  public const string ApplicationName = "SoftwareFactory";

  private const string Extension = ".secret";

  /// <summary>Beside a secret: the date its token expires, as plain text (ADR-0077). Not secret.</summary>
  private const string ExpiryExtension = ".expires";

  /// <summary>The date format of <c>secrets set</c> and the expiry files.</summary>
  public const string DateFormat = "yyyy-MM-dd";

  private readonly IDataProtector _protector = provider.CreateProtector("Factory.Secrets.v1");

  public string Directory { get; } = directory;

  /// <summary>
  /// The store of a data folder, with its own key ring under <c>keys/</c>. On Windows the keys are
  /// encrypted with DPAPI for the user, or, with <paramref name="dpapiNgDescriptor"/> (server hosting,
  /// REQ-018 AC6), with DPAPI-NG for the principals the descriptor names.
  /// </summary>
  public static ProtectedSecretStore Open(string dataDirectory, string? dpapiNgDescriptor = null)
  {
    var keys = new DirectoryInfo(OwnerOnly(Path.Combine(dataDirectory, "keys")));
    var provider = DataProtectionProvider.Create(keys, b =>
    {
      b.SetApplicationName(ApplicationName);
      if (OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(dpapiNgDescriptor))
      {
        b.ProtectKeysWithDpapiNG(dpapiNgDescriptor, DpapiNGProtectionDescriptorFlags.None);
      }
      else if (OperatingSystem.IsWindows())
      {
        b.ProtectKeysWithDpapi();
      }
    });
    return new ProtectedSecretStore(OwnerOnly(Path.Combine(dataDirectory, "secrets")), provider);
  }

  public async Task<string> GetSecretAsync(string name, CancellationToken ct = default)
  {
    var path = PathOf(name);
    if (!File.Exists(path))
    {
      throw new SecretNotFoundException(name);
    }

    var sealedValue = await File.ReadAllTextAsync(path, ct);
    try
    {
      return _protector.Unprotect(sealedValue);
    }
    catch (CryptographicException e)
    {
      throw new SecretUnreadableException(name, "it was stored by another user or with a lost key ring", e);
    }
  }

  /// <summary>
  /// Stores or replaces a secret. The expiry date of the token it replaces goes with it: a new token
  /// has its own date, <paramref name="expiresOn"/>, or none recorded (REQ-008 AC2).
  /// </summary>
  public async Task SetSecretAsync(string name, string value, DateOnly? expiresOn = null, CancellationToken ct = default)
  {
    ArgumentException.ThrowIfNullOrEmpty(value);
    var path = PathOf(name);
    await File.WriteAllTextAsync(path + ".tmp", _protector.Protect(value), ct);
    File.Move(path + ".tmp", path, overwrite: true);
    await SetExpiryAsync(name, expiresOn, ct);
  }

  /// <summary>Records the last day the stored token works; <c>null</c> forgets the date.</summary>
  public async Task SetExpiryAsync(string name, DateOnly? expiresOn, CancellationToken ct = default)
  {
    var path = ExpiryPathOf(name);
    if (expiresOn is { } date)
    {
      await File.WriteAllTextAsync(path, date.ToString(DateFormat, CultureInfo.InvariantCulture), ct);
    }
    else
    {
      File.Delete(path);
    }
  }

  /// <summary>The recorded expiry date of a secret; <c>null</c> when none was recorded or the file cannot be read as a date.</summary>
  public DateOnly? ExpiryOf(string name)
  {
    var path = ExpiryPathOf(name);
    return File.Exists(path) && TryParseDate(File.ReadAllText(path).Trim(), out var date) ? date : null;
  }

  /// <summary>Reads a date as <c>secrets set</c> takes it: <c>yyyy-MM-dd</c>.</summary>
  public static bool TryParseDate(string text, out DateOnly date) =>
    DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

  /// <summary>Removes a secret; false when there was none.</summary>
  public bool Remove(string name)
  {
    var path = PathOf(name);
    if (!File.Exists(path))
    {
      return false;
    }

    File.Delete(path);
    File.Delete(ExpiryPathOf(name));
    return true;
  }

  /// <summary>The names of the stored secrets, never their values.</summary>
  public IReadOnlyList<string> Names() =>
    System.IO.Directory.EnumerateFiles(Directory, "*" + Extension).Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).ToList();

  private string PathOf(string name) =>
    SecretName().IsMatch(name)
      ? Path.Combine(Directory, name + Extension)
      : throw new ArgumentException($"'{name}' is not a secret name: lower-case letters, digits and hyphens, e.g. jira-token.", nameof(name));

  private string ExpiryPathOf(string name) => Path.ChangeExtension(PathOf(name), ExpiryExtension);

  private static string OwnerOnly(string path) => Desktop.StateDirectory.Create(path);

  [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$")]
  private static partial Regex SecretName();
}
