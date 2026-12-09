namespace Factory.Web.Hosting.Desktop;

/// <summary>
/// The per-user folder of the desktop backend's <c>backend.json</c> and lock file (REQ-017 AC4, AC8,
/// ADR-0020). Created so that only the user can list and read it.
/// </summary>
public static class StateDirectory
{
  /// <summary><paramref name="configured"/> when set, else the platform's per-user state folder.</summary>
  public static string Resolve(string configured)
  {
    if (!string.IsNullOrWhiteSpace(configured))
    {
      return Path.GetFullPath(configured);
    }

    if (OperatingSystem.IsLinux())
    {
      var state = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
      var root = string.IsNullOrEmpty(state)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state")
        : state;
      return Path.Combine(root, "software-factory");
    }

    // %LOCALAPPDATA% on Windows (its ACL admits only the user, SYSTEM and administrators),
    // ~/Library/Application Support on macOS.
    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoftwareFactory");
  }

  /// <summary>Creates <paramref name="path"/>; on Linux and macOS with mode 0700, also when it existed.</summary>
  public static string Create(string path)
  {
    if (OperatingSystem.IsWindows())
    {
      Directory.CreateDirectory(path);
      return path;
    }

    const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    Directory.CreateDirectory(path, OwnerOnly);
    File.SetUnixFileMode(path, OwnerOnly);
    return path;
  }
}
