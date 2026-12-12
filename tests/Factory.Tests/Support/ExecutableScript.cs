using System.Diagnostics;

namespace Factory.Tests.Support;

/// <summary>
/// Writes a script a test then runs. On Linux, starting a file fails with "Text file busy" (ETXTBSY)
/// while any process holds it open for writing, and a process another test forks at the same moment
/// inherits the test runner's write handle until its own exec. So on Unix the script is written by a
/// short-lived <c>/bin/sh</c> that has exited before the script runs: the test runner never opens it for
/// writing, and nothing it forks can hold it.
/// </summary>
public static class ExecutableScript
{
  /// <summary>Writes <paramref name="content"/> to <paramref name="path"/>, executable by its owner on Unix.</summary>
  public static void Write(string path, string content)
  {
    if (OperatingSystem.IsWindows())
    {
      File.WriteAllText(path, content);
      return;
    }

    var start = new ProcessStartInfo("/bin/sh") { RedirectStandardInput = true, RedirectStandardError = true };
    foreach (var arg in new[] { "-c", "cat > \"$1\" && chmod 700 \"$1\"", "sh", path })
    {
      start.ArgumentList.Add(arg);
    }

    using var writer = Process.Start(start) ?? throw new InvalidOperationException("/bin/sh could not be started");
    var error = writer.StandardError.ReadToEndAsync();
    writer.StandardInput.Write(content);
    writer.StandardInput.Close();
    writer.WaitForExit();
    if (writer.ExitCode != 0)
    {
      throw new IOException($"{path} could not be written: {error.Result}");
    }
  }
}
