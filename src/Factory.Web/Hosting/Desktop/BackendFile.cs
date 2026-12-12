using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Factory.Web.Hosting.Desktop;

/// <summary>What the desktop app reads to reach the backend: <c>backend.json</c> in the state folder (REQ-017 AC4).</summary>
/// <param name="Url">The loopback address the backend listens on, e.g. <c>http://127.0.0.1:52114</c>.</param>
/// <param name="Token">The per-start token; the API needs it as <c>Authorization: Bearer</c>.</param>
/// <param name="ProcessId">The backend's process, for "Stop backend" (REQ-017 AC6).</param>
public sealed record BackendInfo(string Url, string Token, int ProcessId);

/// <summary>
/// Writes <c>backend.json</c> once the server listens, so the file names the real port, and deletes it
/// when the backend stops. On Linux and macOS the file is created with mode 0600; on Windows the state
/// folder under <c>%LOCALAPPDATA%</c> admits only the user (ADR-0030).
/// </summary>
public sealed class BackendFile(IServer server, IHostApplicationLifetime lifetime, DesktopSession session, BackendLock held, string stateDirectory, ILogger<BackendFile> log)
  : IHostedService
{
  public const string FileName = "backend.json";

  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private readonly BackendLock _lock = held;

  public string Path => System.IO.Path.Combine(stateDirectory, FileName);

  public Task StartAsync(CancellationToken cancellationToken)
  {
    lifetime.ApplicationStarted.Register(() =>
    {
      var url = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
      if (url is null)
      {
        log.LogWarning("The server reports no address; {File} is not written", Path);
        return;
      }

      Write(Path, new BackendInfo(url, session.Token, Environment.ProcessId));
      if (log.IsEnabled(LogLevel.Information))
      {
        log.LogInformation("Desktop backend on {Url}; address and token in {File}", url, Path);
      }
    });
    return Task.CompletedTask;
  }

  public Task StopAsync(CancellationToken cancellationToken)
  {
    File.Delete(Path);
    return Task.CompletedTask;
  }

  /// <summary>Reads a <c>backend.json</c>, e.g. in the desktop app's place.</summary>
  public static BackendInfo Read(string path) =>
    JsonSerializer.Deserialize<BackendInfo>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"{path} is empty");

  /// <summary>Writes the file in one step: a private temporary file first, then moved into place.</summary>
  public static void Write(string path, BackendInfo info)
  {
    var temporary = path + ".tmp";
    var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
    if (!OperatingSystem.IsWindows())
    {
      options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
      File.Delete(temporary); // UnixCreateMode applies only to a new file.
    }

    using (var stream = new FileStream(temporary, options))
    {
      JsonSerializer.Serialize(stream, info, Json);
    }

    File.Move(temporary, path, overwrite: true);
  }
}
