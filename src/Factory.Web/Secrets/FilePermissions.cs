using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Factory.Web.Secrets;

/// <summary>
/// Restricts files and folders with sensitive content (QUAL-010): the database, bundles,
/// trajectories, workspaces, the mirror and the secrets. On Linux and macOS: mode 0700 for folders
/// and 0600 for files, owned by the account the factory runs as. On Windows: inheritance off, full
/// control for the current account, the configured service account and operators' group
/// (<c>Factory:ServiceAccountSid</c>, <c>Factory:OperatorsGroupSid</c>), SYSTEM and Administrators;
/// so an operator who runs the <c>secrets</c> command does not lock the service out.
/// </summary>
public static class FilePermissions
{
  /// <summary>The accounts given access on Windows besides SYSTEM and Administrators, without duplicates or blanks.</summary>
  public static IReadOnlyList<string> Accounts(string current, IEnumerable<string?> configured) =>
    new[] { current }.Concat(configured).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim())
      .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

  /// <summary>Restricts <paramref name="path"/>; throws when this account may not change its permissions.</summary>
  /// <param name="alsoAllowed">SIDs that keep access on Windows (the service account, the operators' group).</param>
  public static void RestrictToOwner(string path, IEnumerable<string?>? alsoAllowed = null)
  {
    if (OperatingSystem.IsWindows())
    {
      RestrictOnWindows(path, alsoAllowed ?? []);
      return;
    }

    var mode = Directory.Exists(path)
      ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
      : UnixFileMode.UserRead | UnixFileMode.UserWrite;
    File.SetUnixFileMode(path, mode);
  }

  /// <summary>Like <see cref="RestrictToOwner"/>, but returns why it could not instead of throwing.</summary>
  /// <returns><c>null</c> when restricted, else the reason.</returns>
  public static string? TryRestrictToOwner(string path, IEnumerable<string?>? alsoAllowed = null)
  {
    try
    {
      RestrictToOwner(path, alsoAllowed);
      return null;
    }
    catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException or IdentityNotMappedException or ArgumentException)
    {
      return $"{path} could not be restricted ({e.Message}). Give the service account Full control of it (docs/deploy-windows.md).";
    }
  }

  [SupportedOSPlatform("windows")]
  private static void RestrictOnWindows(string path, IEnumerable<string?> alsoAllowed)
  {
    var sids = Accounts(WindowsIdentity.GetCurrent().User!.Value, alsoAllowed)
      .Select(s => new SecurityIdentifier(s))
      .Append(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null))
      .Append(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null))
      .Distinct()
      .ToList();
    if (Directory.Exists(path))
    {
      var security = new DirectorySecurity();
      security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
      foreach (var sid in sids)
      {
        security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
      }

      new DirectoryInfo(path).SetAccessControl(security);
    }
    else
    {
      var security = new FileSecurity();
      security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
      foreach (var sid in sids)
      {
        security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow));
      }

      new FileInfo(path).SetAccessControl(security);
    }
  }
}
