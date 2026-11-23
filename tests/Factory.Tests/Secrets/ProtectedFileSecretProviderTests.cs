using System.Text.Json;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Factory.Tests.Secrets;

/// <summary>QUAL-005: the protected secrets file. On Linux the key ring is not DPAPI-NG encrypted; the rest is the same.</summary>
public sealed class ProtectedFileSecretProviderTests : IDisposable
{
  private readonly TempDirectory _temp = new();

  public void Dispose() => _temp.Dispose();

  private string File => Path.Combine(_temp.Path, "secrets.json");

  private ProtectedFileSecretProvider Provider(string keys = "keys") =>
    new(File, ProtectedFileSecretProvider.Protection(Path.Combine(_temp.Path, keys), dpapiNgRule: null));

  [Fact]
  public async Task GetSecretAsync_WhenStored_ShouldReturnTheValueButTheFileShouldNotHoldIt()
  {
    await Provider().SetAsync("jira-token", "s3cret-value", new DateOnly(2027, 1, 31));

    Assert.Equal("s3cret-value", await Provider().GetSecretAsync("jira-token"));
    Assert.DoesNotContain("s3cret-value", System.IO.File.ReadAllText(File));
    Assert.Equal(new DateOnly(2027, 1, 31), await Provider().GetExpiryAsync("jira-token"));
  }

  [Fact]
  public async Task GetSecretAsync_WhenAValueWasCopiedUnderAnotherName_ShouldNotDecryptIt()
  {
    var provider = Provider();
    await provider.SetAsync("jira-token", "jira-value", null);
    await provider.SetAsync("bitbucket-token", "bitbucket-value", null);
    var entries = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(File))!;
    entries["bitbucket-token"] = entries["jira-token"];
    System.IO.File.WriteAllText(File, JsonSerializer.Serialize(entries));

    await Assert.ThrowsAsync<SecretNotFoundException>(() => provider.GetSecretAsync("bitbucket-token"));
  }

  [Fact]
  public async Task GetSecretAsync_WhenTheKeyRingIsAnotherOne_ShouldReportItMissingWithoutTheValue()
  {
    await Provider("keys-a").SetAsync("jira-token", "jira-value", null);

    var error = await Assert.ThrowsAsync<SecretNotFoundException>(() => Provider("keys-b").GetSecretAsync("jira-token"));

    Assert.DoesNotContain("jira-value", error.Message);
  }

  [Fact]
  public async Task SetAsync_WhenWritten_ShouldRestrictTheFileToTheOwner()
  {
    await Provider().SetAsync("jira-token", "v", null);

    if (!OperatingSystem.IsWindows())
    {
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, System.IO.File.GetUnixFileMode(File));
    }
  }

  [Fact]
  public async Task RemoveAsync_WhenTheSecretExists_ShouldRemoveOnlyIt()
  {
    var provider = Provider();
    await provider.SetAsync("a", "1", null);
    await provider.SetAsync("b", "2", null);

    Assert.True(await provider.RemoveAsync("a"));
    Assert.Equal(["b"], (await provider.ListAsync()).Select(e => e.Name));
  }

  [Theory]
  [InlineData("")]
  [InlineData("../evil")]
  [InlineData("with space")]
  public async Task SetAsync_WhenTheNameIsNotASecretName_ShouldRefuse(string name) =>
    await Assert.ThrowsAsync<ArgumentException>(() => Provider().SetAsync(name, "v", null));

  [Fact]
  public async Task SecretsCommand_WhenSettingAndListing_ShouldReadTheValueFromInputAndNeverPrintIt()
  {
    var (configuration, environment) = Settings("ProtectedFile");
    var output = new StringWriter();

    var set = await SecretsCommand.RunAsync(["set", "teamcity-token", "--expires", "2027-03-01"], configuration, environment, new StringReader("tc-value\n"), output);
    var list = await SecretsCommand.RunAsync(["list"], configuration, environment, new StringReader(""), output);

    Assert.Equal((0, 0), (set, list));
    Assert.Contains("teamcity-token\t2027-03-01", output.ToString());
    Assert.DoesNotContain("tc-value", output.ToString());
  }

  [Theory]
  [InlineData("Environment", new[] { "list" }, "ProtectedFile provider only")]
  [InlineData("ProtectedFile", new[] { "set", "x", "--expires", "31.01.2027" }, "yyyy-MM-dd")]
  [InlineData("ProtectedFile", new[] { "frobnicate" }, "Usage")]
  public async Task SecretsCommand_WhenUsedWrongly_ShouldSayWhyAndFail(string provider, string[] args, string message)
  {
    var (configuration, environment) = Settings(provider);
    var output = new StringWriter();

    var code = await SecretsCommand.RunAsync(args, configuration, environment, new StringReader("v\n"), output);

    Assert.Equal(2, code);
    Assert.Contains(message, output.ToString());
  }

  private (IConfiguration, IHostEnvironment) Settings(string provider)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Factory:Secrets:Provider"] = provider,
      ["Factory:Secrets:File"] = File,
      ["Factory:Secrets:KeysDirectory"] = Path.Combine(_temp.Path, "keys"),
    }).Build();
    return (configuration, new DevelopmentEnvironment(_temp.Path));
  }

  private sealed class DevelopmentEnvironment(string root) : IHostEnvironment
  {
    public string EnvironmentName { get; set; } = Environments.Development;

    public string ApplicationName { get; set; } = "Factory.Web";

    public string ContentRootPath { get; set; } = root;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
  }

  [Fact]
  public async Task SecretsCommand_WhenAPersonTypesTheValue_ShouldPromptWithoutShowingIt()
  {
    var (configuration, environment) = Settings("ProtectedFile");
    var output = new StringWriter();

    var code = await SecretsCommand.RunAsync(["set", "jira-token"], configuration, environment, new StringReader("typed-value\n"), output, prompt: true);

    Assert.Equal(0, code);
    Assert.Contains("Value of jira-token (typing is not shown)", output.ToString());
    Assert.DoesNotContain("typed-value", output.ToString());
  }

  [Fact]
  public void Accounts_WhenAServiceAccountAndOperatorsAreConfigured_ShouldKeepThemNextToTheCurrentAccount() =>
    Assert.Equal(["S-1-5-21-9-1", "S-1-5-21-9-2", "S-1-5-21-9-3"], FilePermissions.Accounts("S-1-5-21-9-1", ["S-1-5-21-9-2", " ", null, "s-1-5-21-9-1", "S-1-5-21-9-3"]));

  [Fact]
  public void TryRestrictToOwner_WhenItCannot_ShouldSayWhyInsteadOfThrowing() =>
    Assert.Contains("Full control", FilePermissions.TryRestrictToOwner(Path.Combine(_temp.Path, "missing", "file")));
}
