namespace Factory.Tests.Support;

/// <summary>Finds the repository root (the folder with SoftwareFactory.slnx) from the test output folder.</summary>
public static class RepositoryRoot
{
  public static string Path { get; } = Find();

  public static string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

  private static string Find()
  {
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "SoftwareFactory.slnx")))
    {
      dir = dir.Parent;
    }

    return dir?.FullName ?? throw new InvalidOperationException("SoftwareFactory.slnx not found above " + AppContext.BaseDirectory);
  }
}
