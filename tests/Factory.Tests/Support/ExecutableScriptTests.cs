namespace Factory.Tests.Support;

public sealed class ExecutableScriptTests : IDisposable
{
  private readonly TempDirectory _folder = new();

  [Fact]
  public async Task Write_WhenTheScriptIsRun_ShouldPrintWhatItWasWritten()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    var script = Path.Combine(_folder.Path, "hello");

    ExecutableScript.Write(script, "#!/bin/sh\necho \"hello $1\"\n");

    var (exitCode, output) = await ProcessRun.RunAsync(_folder.Path, script, ["world"], new Dictionary<string, string>());
    Assert.Equal((0, "hello world\n"), (exitCode, output));
    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(script));
  }

  [Fact]
  public void Write_WhenTheFolderIsMissing_ShouldThrow() =>
    Assert.ThrowsAny<IOException>(() => ExecutableScript.Write(Path.Combine(_folder.Path, "missing", "hello"), "#!/bin/sh\n"));

  public void Dispose() => _folder.Dispose();
}
