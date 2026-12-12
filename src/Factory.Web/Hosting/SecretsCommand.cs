using Factory.Core;

namespace Factory.Web.Hosting;

/// <summary>
/// <c>Factory.Web secrets set|expires|remove|list</c>: stores the orchestrator's tokens in the
/// <see cref="ProtectedSecretStore"/> of the configured data folder (QUAL-005). <c>set</c> reads the
/// value from the first line of standard input, so it never appears in the shell's history or the
/// process list. The desktop app's first-run wizard (REQ-017 AC5, ADR-0054) stores tokens through it too.
/// The optional date is the last day the token works; the health page warns 14 days before it (REQ-008 AC2, ADR-0078).
/// </summary>
public static class SecretsCommand
{
  public const string Name = "secrets";

  public const string Usage =
    "usage: secrets set <name> [<expires yyyy-MM-dd>] (value on standard input) | secrets expires <name> <yyyy-MM-dd|none> | secrets remove <name> | secrets list";

  /// <summary>Runs the command; returns the process exit code.</summary>
  public static async Task<int> RunAsync(
    IReadOnlyList<string> args, string dataDirectory, string? keyProtectionDescriptor, TextReader input, TextWriter output, TextWriter error)
  {
    var store = ProtectedSecretStore.Open(dataDirectory, keyProtectionDescriptor);
    try
    {
      switch (args)
      {
        case ["set", var name]:
          return await SetAsync(store, name, null, input, output, error);
        case ["set", var name, var expires]:
          if (!ProtectedSecretStore.TryParseDate(expires, out var expiresOn))
          {
            await error.WriteLineAsync($"'{expires}' is not a date yyyy-MM-dd.");
            return 2;
          }

          return await SetAsync(store, name, expiresOn, input, output, error);
        case ["expires", var name, var date]:
          if (!store.Names().Contains(name))
          {
            await error.WriteLineAsync($"There is no secret '{name}'.");
            return 1;
          }

          if (date == "none")
          {
            await store.SetExpiryAsync(name, null);
            await output.WriteLineAsync($"Forgot the expiry date of '{name}'.");
            return 0;
          }

          if (!ProtectedSecretStore.TryParseDate(date, out var on))
          {
            await error.WriteLineAsync($"'{date}' is not a date yyyy-MM-dd.");
            return 2;
          }

          await store.SetExpiryAsync(name, on);
          await output.WriteLineAsync($"'{name}' expires on {Date(on)}.");
          return 0;
        case ["remove", var name]:
          var removed = store.Remove(name);
          await output.WriteLineAsync(removed ? $"Removed '{name}'." : $"There is no secret '{name}'.");
          return removed ? 0 : 1;
        case ["list"]:
          foreach (var name in store.Names())
          {
            await output.WriteLineAsync(store.ExpiryOf(name) is { } expiry ? $"{name}  expires {Date(expiry)}" : name);
          }

          return 0;
        default:
          await error.WriteLineAsync(Usage);
          return 2;
      }
    }
    catch (ArgumentException e)
    {
      await error.WriteLineAsync(e.Message);
      return 2;
    }
  }

  private static async Task<int> SetAsync(ProtectedSecretStore store, string name, DateOnly? expires, TextReader input, TextWriter output, TextWriter error)
  {
    var value = (await input.ReadLineAsync())?.Trim();
    if (string.IsNullOrEmpty(value))
    {
      await error.WriteLineAsync($"No value for '{name}' on standard input.");
      return 1;
    }

    await store.SetSecretAsync(name, value, expires);
    await output.WriteLineAsync($"Stored '{name}' in {store.Directory}" + (expires is { } on ? $"; it expires on {Date(on)}." : "."));
    return 0;
  }

  private static string Date(DateOnly date) => date.ToString(ProtectedSecretStore.DateFormat, System.Globalization.CultureInfo.InvariantCulture);

  /// <summary>The command's words: those before the first option, so <c>--Factory:DataDirectory=…</c> stays configuration.</summary>
  public static IReadOnlyList<string> Words(IEnumerable<string> args) => args.TakeWhile(a => !a.StartsWith('-')).ToList();

  /// <summary>The data folder the backend would use: <c>Factory:DataDirectory</c> against the content root.</summary>
  public static string DataDirectory(IConfiguration configuration, string contentRoot)
  {
    var options = configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>() ?? new FactoryOptions();
    return Path.GetFullPath(options.DataDirectory, contentRoot);
  }
}
