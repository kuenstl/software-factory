namespace Factory.Tests.Support;

/// <summary>A fresh folder per test, deleted on dispose.</summary>
public sealed class TempDirectory : IDisposable
{
  public TempDirectory()
  {
    Path = Directory.CreateTempSubdirectory("factory-tests-").FullName;
  }

  public string Path { get; }

  public void Dispose()
  {
    try
    {
      Directory.Delete(Path, recursive: true);
    }
    catch (IOException)
    {
      // SQLite may still hold the file on Windows for a moment; the OS temp cleanup removes it.
    }
    catch (UnauthorizedAccessException)
    {
    }
  }
}
