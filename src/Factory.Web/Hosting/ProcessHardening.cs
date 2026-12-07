using System.Runtime.InteropServices;

namespace Factory.Web.Hosting;

/// <summary>
/// Makes the orchestrator's process unreadable for other processes of its own account (ADR-0018).
/// Code an agent wrote runs as that account; on Linux it could otherwise read the orchestrator's
/// environment (<c>/proc/&lt;pid&gt;/environ</c>, where development secrets live) and memory (where
/// every token lives once read). <c>prctl(PR_SET_DUMPABLE, 0)</c> hands those files to root and
/// refuses ptrace. Windows has no such switch; there the agent must run under another account
/// (RISK-001).
/// </summary>
internal static class ProcessHardening
{
  private const int SetDumpable = 4; // PR_SET_DUMPABLE, linux/prctl.h

  /// <returns>Whether the process is now protected.</returns>
  public static bool Apply()
  {
    if (!OperatingSystem.IsLinux())
    {
      return false;
    }

    try
    {
      return Prctl(SetDumpable, 0, 0, 0, 0) == 0;
    }
    catch (DllNotFoundException)
    {
      return false;
    }
    catch (EntryPointNotFoundException)
    {
      return false;
    }
  }

  [DllImport("libc", EntryPoint = "prctl", SetLastError = true)]
  private static extern int Prctl(int option, ulong arg2, ulong arg3, ulong arg4, ulong arg5);
}
