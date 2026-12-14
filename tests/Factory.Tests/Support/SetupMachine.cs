using System.Text.Json;
using System.Text.Json.Serialization;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace Factory.Tests.Support;

/// <summary>
/// A desktop backend's data folder on a fresh machine, and the configuration the backend executable
/// builds for <c>setup</c> and <c>secrets</c>: the bundled <c>appsettings.json</c> (Mode=Demo, project
/// ACME), the data folder's <c>settings.json</c> (<see cref="UserSettings"/>) and the desktop app's
/// arguments (REQ-017 AC5, ADR-0054).
/// </summary>
public sealed class SetupMachine : IDisposable
{
  private readonly TempDirectory _data = new();

  /// <summary>Arguments as the desktop app passes them; a test may change them before running a command.</summary>
  public Dictionary<string, string?> Arguments { get; } = [];

  public SetupMachine()
  {
    Arguments["Factory:Hosting"] = "Desktop";
    Arguments["Factory:Secrets"] = "Protected";
    Arguments["Factory:DataDirectory"] = _data.Path;
  }

  /// <summary>The command-line tools <c>setup check</c> finds; <c>null</c> looks for none.</summary>
  public AgentDetection? Detection { get; set; }

  /// <summary>The git <c>setup reach</c> asks; <c>null</c> would use this machine's git.</summary>
  public RepositoryLookup? Lookup { get; set; }

  public string DataDirectory => _data.Path;

  public string SettingsFile => Path.Combine(_data.Path, UserSettings.FileName);

  /// <summary>The configuration as <c>Program.cs</c> builds it before it runs a command.</summary>
  public ConfigurationManager Configuration()
  {
    var configuration = new ConfigurationManager();
    configuration.AddJsonFile(RepositoryRoot.Combine("src", "Factory.Web", "appsettings.json"), optional: false);
    configuration.AddInMemoryCollection(Arguments);
    UserSettings.AddTo(configuration, RepositoryRoot.Combine("src", "Factory.Web"));
    return configuration;
  }

  /// <summary>Runs <c>setup …</c> with <paramref name="input"/> on standard input.</summary>
  public async Task<(int Exit, string Output, string Error)> SetupAsync(string input, params string[] words)
  {
    var output = new StringWriter();
    var error = new StringWriter();
    var exit = await SetupCommand.RunAsync(words, Configuration(), RepositoryRoot.Combine("src", "Factory.Web"), null, new StringReader(input), output, error, Detection, Lookup);
    return (exit, output.ToString(), error.ToString());
  }

  /// <summary><c>setup check</c>, read back as the wizard reads it.</summary>
  public async Task<SetupReport> CheckAsync()
  {
    var (exit, output, error) = await SetupAsync("", "check");
    Assert.True(exit == 0, error);
    // Ready and Done are computed: written, not read back.
    var options = new JsonSerializerOptions(SetupCommand.Json) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };
    return JsonSerializer.Deserialize<SetupReport>(output, options)!;
  }

  /// <summary><c>setup tokens</c>, read back as the wizard reads it.</summary>
  public async Task<IReadOnlyList<SetupSecret>> TokensAsync()
  {
    var (exit, output, error) = await SetupAsync("", "tokens");
    Assert.True(exit == 0, error);
    return JsonSerializer.Deserialize<List<SetupSecret>>(output, SetupCommand.Json)!;
  }

  /// <summary><c>secrets set &lt;name&gt;</c>, as the wizard runs it.</summary>
  public async Task StoreSecretAsync(string name, string value)
  {
    var error = new StringWriter();
    var exit = await SecretsCommand.RunAsync(["set", name], _data.Path, null, new StringReader(value + "\n"), TextWriter.Null, error);
    Assert.True(exit == 0, error.ToString());
  }

  /// <summary>Every file and folder in the data folder, relative to it.</summary>
  public IReadOnlyList<string> Entries() =>
    Directory.EnumerateFileSystemEntries(_data.Path, "*", SearchOption.AllDirectories).Select(e => Path.GetRelativePath(_data.Path, e)).ToList();

  public void Dispose() => _data.Dispose();
}
