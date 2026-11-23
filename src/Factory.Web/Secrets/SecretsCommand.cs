using System.Globalization;
using Factory.Web.Hosting;

namespace Factory.Web.Secrets;

/// <summary>
/// <c>Factory.Web secrets set &lt;name&gt; [--expires yyyy-MM-dd]</c> (the value is read from standard
/// input, never from the command line), <c>secrets list</c> (names and expiry dates only) and
/// <c>secrets remove &lt;name&gt;</c>, for the <c>ProtectedFile</c> provider (QUAL-005). Run it as an
/// account the DPAPI-NG rule names (docs/deploy-windows.md).
/// </summary>
public static class SecretsCommand
{
  public const string Usage = """
    Usage:
      secrets set <name> [--expires yyyy-MM-dd]   reads the value from standard input
      secrets list                                names and expiry dates, never values
      secrets remove <name>
    Names used by the factory: jira-token, bitbucket-token, teamcity-token, copilot-token.
    """;

  public static async Task<int> RunAsync(string[] args, IConfiguration configuration, IHostEnvironment environment, TextReader input, TextWriter output)
  {
    var options = configuration.GetSection(SecretsOptions.Section).Get<SecretsOptions>() ?? new SecretsOptions();
    if (options.Provider != SecretsProviderKind.ProtectedFile)
    {
      await output.WriteLineAsync($"Factory:Secrets:Provider is {options.Provider}; the secrets command manages the ProtectedFile provider only.");
      return 2;
    }

    ProtectedFileSecretProvider secrets;
    try
    {
      secrets = ProductionHosting.OpenProtectedFile(options, environment);
    }
    catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException)
    {
      await output.WriteLineAsync(e.Message);
      return 2;
    }

    switch (args)
    {
      case ["set", var name, .. var rest]:
        DateOnly? expires = null;
        if (rest is ["--expires", var date])
        {
          if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
          {
            await output.WriteLineAsync($"--expires wants yyyy-MM-dd, not \"{date}\".");
            return 2;
          }

          expires = parsed;
        }
        else if (rest.Length > 0)
        {
          await output.WriteLineAsync(Usage);
          return 2;
        }

        var value = (await input.ReadLineAsync())?.Trim();
        if (string.IsNullOrEmpty(value))
        {
          await output.WriteLineAsync("No value on standard input; nothing stored.");
          return 2;
        }

        try
        {
          await secrets.SetAsync(name, value, expires);
        }
        catch (ArgumentException e)
        {
          await output.WriteLineAsync(e.Message);
          return 2;
        }

        await output.WriteLineAsync($"Stored {name}" + (expires is { } on ? $", expires {on:yyyy-MM-dd}." : "."));
        return 0;

      case ["list"]:
        foreach (var (name, expiresOn) in await secrets.ListAsync())
        {
          await output.WriteLineAsync($"{name}\t{(expiresOn is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "no expiry recorded")}");
        }

        return 0;

      case ["remove", var name]:
        await output.WriteLineAsync(await secrets.RemoveAsync(name) ? $"Removed {name}." : $"No secret {name}.");
        return 0;

      default:
        await output.WriteLineAsync(Usage);
        return 2;
    }
  }
}
