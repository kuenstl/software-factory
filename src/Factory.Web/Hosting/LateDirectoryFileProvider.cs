using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace Factory.Web.Hosting;

/// <summary>
/// Files of a folder that may not exist yet, e.g. the web UI before <c>npm run build</c> (REQ-020).
/// <see cref="PhysicalFileProvider"/> refuses a missing folder; this one answers "not found" until
/// the folder appears and then serves it, so the backend needs no restart after a build.
/// </summary>
public sealed class LateDirectoryFileProvider(string root) : IFileProvider, IDisposable
{
  private readonly object _gate = new();
  private PhysicalFileProvider? _inner;

  public IFileInfo GetFileInfo(string subpath) => Inner()?.GetFileInfo(subpath) ?? new NotFoundFileInfo(subpath);

  public IDirectoryContents GetDirectoryContents(string subpath) => Inner()?.GetDirectoryContents(subpath) ?? NotFoundDirectoryContents.Singleton;

  public IChangeToken Watch(string filter) => Inner()?.Watch(filter) ?? NullChangeToken.Singleton;

  private PhysicalFileProvider? Inner()
  {
    if (_inner is not null)
    {
      return _inner;
    }

    lock (_gate)
    {
      if (_inner is null && Directory.Exists(root))
      {
        _inner = new PhysicalFileProvider(root);
      }

      return _inner;
    }
  }

  public void Dispose() => _inner?.Dispose();
}
