using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Factory.Web.Secrets;

/// <summary>
/// Restricts files and folders with sensitive content to the account the factory runs as
/// (QUAL-010): the database, bundles, trajectories, workspaces and secrets. On Linux and macOS:
/// mode 0700 for folders and 0600 for files. On Windows: inheritance off, full control for the
/// service account, SYSTEM and the Administrators group only.
/// </summary>
public static class FilePermissions
{
  public static void RestrictToOwner(string path)
  {
    if (OperatingSystem.IsWindows())
    {
      RestrictOnWindows(path);
      return;
    }

    var mode = Directory.Exists(path)
      ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
      : UnixFileMode.UserRead | UnixFileMode.UserWrite;
    File.SetUnixFileMode(path, mode);
  }

  [SupportedOSPlatform("windows")]
  private static void RestrictOnWindows(string path)
  {
    var owner = WindowsIdentity.GetCurrent().User!;
    var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
    var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
    if (Directory.Exists(path))
    {
      var security = new DirectorySecurity();
      security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
      foreach (var sid in new[] { owner, system, administrators })
      {
        security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
      }

      new DirectoryInfo(path).SetAccessControl(security);
    }
    else
    {
      var security = new FileSecurity();
      security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
      foreach (var sid in new[] { owner, system, administrators })
      {
        security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow));
      }

      new FileInfo(path).SetAccessControl(security);
    }
  }
}
