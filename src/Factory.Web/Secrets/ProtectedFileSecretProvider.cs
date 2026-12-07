using System.Text.Json;
using Factory.Core.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace Factory.Web.Secrets;

/// <summary>
/// Secrets in a JSON file whose values are encrypted with ASP.NET Core Data Protection (QUAL-005).
/// On Windows the key ring is encrypted with DPAPI-NG to a protection descriptor such as the
/// gMSA's SID (<c>ProtectKeysWithDpapiNG</c>), so only that account (and whoever else the rule
/// names) can decrypt it. Each value is bound to its name: a value copied under another name does
/// not decrypt. Expiry dates are stored in clear text next to the values; they are not secret.
/// </summary>
public sealed class ProtectedFileSecretProvider : ISecretProvider
{
  public const string Purpose = "Factory.Secrets.v1";

  private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
  private readonly string _file;
  private readonly IDataProtectionProvider _protection;
  private readonly SemaphoreSlim _gate = new(1, 1);

  private readonly IReadOnlyList<string?> _alsoAllowed;

  /// <param name="alsoAllowed">SIDs that keep access to the file (the service account, the operators' group).</param>
  public ProtectedFileSecretProvider(string file, IDataProtectionProvider protection, IReadOnlyList<string?>? alsoAllowed = null)
  {
    _file = Path.GetFullPath(file);
    _protection = protection;
    _alsoAllowed = alsoAllowed ?? [];
  }

  /// <summary>The Data Protection setup shared by the service and the <c>secrets</c> command.</summary>
  /// <param name="dpapiNgRule"><c>null</c>: the keys are not encrypted at rest (development and tests only).</param>
  public static IDataProtectionProvider Protection(string keysDirectory, string? dpapiNgRule) =>
    DataProtectionProvider.Create(new DirectoryInfo(keysDirectory), builder =>
    {
      builder.SetApplicationName("SoftwareFactory.Secrets");
      if (dpapiNgRule is not null)
      {
        if (!OperatingSystem.IsWindows())
        {
          throw new PlatformNotSupportedException("Factory:Secrets:DpapiNgRule needs Windows (DPAPI-NG)");
        }

        builder.ProtectKeysWithDpapiNG(dpapiNgRule, DpapiNGProtectionDescriptorFlags.None);
      }
    });

  public async Task<string> GetSecretAsync(string name, CancellationToken ct = default)
  {
    var entry = (await ReadAsync(ct)).GetValueOrDefault(name) ?? throw new SecretNotFoundException(name);
    try
    {
      return Protector(name).Unprotect(entry.Value);
    }
    catch (System.Security.Cryptography.CryptographicException)
    {
      // Never the value, never the key: only that this account cannot read this secret.
      throw new SecretNotFoundException(name);
    }
  }

  public async Task<DateOnly?> GetExpiryAsync(string name, CancellationToken ct = default) =>
    (await ReadAsync(ct)).GetValueOrDefault(name)?.Expires;

  /// <summary>The names and expiry dates, never the values.</summary>
  public async Task<IReadOnlyList<(string Name, DateOnly? Expires)>> ListAsync(CancellationToken ct = default) =>
    (await ReadAsync(ct)).OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => (e.Key, e.Value.Expires)).ToList();

  public async Task SetAsync(string name, string value, DateOnly? expires, CancellationToken ct = default)
  {
    RequireName(name);
    if (string.IsNullOrEmpty(value))
    {
      throw new ArgumentException("A secret cannot be empty");
    }

    await ChangeAsync(entries => entries[name] = new Entry(Protector(name).Protect(value), expires), ct);
  }

  /// <returns>Whether the secret existed.</returns>
  public async Task<bool> RemoveAsync(string name, CancellationToken ct = default)
  {
    var removed = false;
    await ChangeAsync(entries => removed = entries.Remove(name), ct);
    return removed;
  }

  /// <summary>The stored form of one secret.</summary>
  public sealed record Entry(string Value, DateOnly? Expires);

  private IDataProtector Protector(string name) => _protection.CreateProtector(Purpose, name);

  private async Task ChangeAsync(Action<Dictionary<string, Entry>> change, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      var entries = new Dictionary<string, Entry>(await ReadAsync(ct), StringComparer.Ordinal);
      change(entries);
      Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
      var temporary = _file + ".tmp";
      await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(entries, Json), ct);
      FilePermissions.RestrictToOwner(temporary, _alsoAllowed);
      File.Move(temporary, _file, overwrite: true);
    }
    finally
    {
      _gate.Release();
    }
  }

  private async Task<IReadOnlyDictionary<string, Entry>> ReadAsync(CancellationToken ct) =>
    File.Exists(_file)
      ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(await File.ReadAllTextAsync(_file, ct), Json) ?? []
      : new Dictionary<string, Entry>();

  private static void RequireName(string name)
  {
    if (name.Length is 0 or > 64 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
    {
      throw new ArgumentException($"'{name}' is not a secret name (letters, digits, '-', '_', '.')");
    }
  }
}
