using Microsoft.Extensions.Configuration.Json;

namespace Factory.Web.Hosting;

/// <summary>
/// <c>&lt;DataDirectory&gt;/settings.json</c>: this machine's settings, written by the desktop app's
/// first-run wizard through <see cref="SetupCommand"/> (REQ-017 AC5, ADR-0053). It overrides the
/// bundled <c>appsettings.json</c> (which says <c>Mode=Demo</c>); environment variables and command-line
/// arguments, such as the desktop app's <c>--Factory:Hosting=Desktop</c>, still override it. It never
/// holds a token: those stay in the protected store.
/// </summary>
public static class UserSettings
{
  public const string FileName = "settings.json";

  /// <summary>The settings file of the data folder the configuration names.</summary>
  public static string PathOf(IConfiguration configuration, string contentRoot) =>
    Path.Combine(SecretsCommand.DataDirectory(configuration, contentRoot), FileName);

  /// <summary>Adds the settings file, if there is one, right after the last JSON file of the configuration.</summary>
  public static void AddTo(ConfigurationManager configuration, string contentRoot)
  {
    var path = PathOf(configuration, contentRoot);
    var sources = configuration.Sources;
    var after = sources.Select((s, i) => (s, i)).LastOrDefault(x => x.s is JsonConfigurationSource, (null!, -1)).Item2;
    var source = new JsonConfigurationSource { Path = path, Optional = true, ReloadOnChange = false };
    source.ResolveFileProvider();
    sources.Insert(after + 1, source);
  }

  /// <summary>
  /// The configuration without the bundled <c>appsettings*.json</c>: what this machine sets. The
  /// first-run check (<see cref="RealModeReadiness"/>) reads it, so the demo's <c>ACME</c> project and
  /// repository do not count as configured.
  /// </summary>
  public static IConfigurationRoot WithoutBundledSettings(IConfigurationBuilder configuration)
  {
    var builder = new ConfigurationBuilder();
    foreach (var source in configuration.Sources)
    {
      if (source is JsonConfigurationSource { Path: { } file } && Path.GetFileName(file).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase))
      {
        continue;
      }

      builder.Add(source);
    }

    return builder.Build();
  }
}
