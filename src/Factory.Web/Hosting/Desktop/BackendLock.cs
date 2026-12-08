namespace Factory.Web.Hosting.Desktop;

/// <summary>
/// One desktop backend per user (REQ-017 AC8): an exclusive lock on <c>backend.lock</c> in the
/// state folder, held until the backend stops. The operating system releases it when the process
/// dies, so a crash leaves no stale lock.
/// </summary>
public sealed class BackendLock : IDisposable
{
  public const string FileName = "backend.lock";

  private readonly FileStream _file;

  private BackendLock(FileStream file) => _file = file;

  /// <summary>Takes the lock, or throws <see cref="BackendAlreadyRunningException"/> when another backend holds it.</summary>
  public static BackendLock Acquire(string stateDirectory)
  {
    var path = Path.Combine(stateDirectory, FileName);
    try
    {
      // FileShare.None is a lock the OS enforces between processes (flock on Linux and macOS).
      return new BackendLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
    }
    catch (IOException e)
    {
      throw new BackendAlreadyRunningException(stateDirectory, e);
    }
  }

  public void Dispose() => _file.Dispose();
}

/// <summary>Another backend of this user runs already; its address is in <c>backend.json</c>.</summary>
public sealed class BackendAlreadyRunningException(string stateDirectory, Exception inner)
  : InvalidOperationException(
    $"A factory backend already runs for this user; its address is in {Path.Combine(stateDirectory, BackendFile.FileName)}. Only one backend runs per user (REQ-017 AC8).",
    inner);
