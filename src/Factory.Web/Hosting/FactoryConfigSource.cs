using Factory.Core;
using Factory.Core.Configuration;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>Loads the configured <c>factory/</c> folder afresh on every call (REQ-010 AC4).</summary>
public sealed class FactoryConfigSource(FactoryConfigLoader loader, IOptions<FactoryOptions> options, IHostEnvironment environment)
{
  /// <summary>The absolute path of the configured folder.</summary>
  public string Directory => Path.GetFullPath(options.Value.ConfigDirectory, environment.ContentRootPath);

  public Task<ConfigLoadResult> LoadAsync(CancellationToken ct = default) => loader.LoadAsync(Directory, ct);
}
