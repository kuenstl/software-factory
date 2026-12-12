using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>QUAL-005, ADR-0030: tokens stored encrypted with Data Protection.</summary>
public sealed class ProtectedSecretStoreTests : IDisposable
{
  private readonly TempDirectory _data = new();

  public void Dispose() => _data.Dispose();

  [Fact]
  public async Task GetSecretAsync_WhenStored_ShouldReturnTheValueButNotKeepItInClearText()
  {
    var store = ProtectedSecretStore.Open(_data.Path);

    await store.SetSecretAsync("jira-token", "jira-secret-value-42");

    Assert.Equal("jira-secret-value-42", await ProtectedSecretStore.Open(_data.Path).GetSecretAsync("jira-token"));
    var onDisk = Directory.EnumerateFiles(_data.Path, "*", SearchOption.AllDirectories).Select(File.ReadAllText);
    Assert.DoesNotContain(onDisk, text => text.Contains("jira-secret-value-42"));
  }

  [Fact]
  public async Task GetSecretAsync_WhenMissing_ShouldThrowSecretNotFound()
  {
    var error = await Assert.ThrowsAsync<SecretNotFoundException>(() => ProtectedSecretStore.Open(_data.Path).GetSecretAsync("bitbucket-token"));

    Assert.Contains("bitbucket-token", error.Message);
  }

  [Fact]
  public async Task GetSecretAsync_WhenTheKeyRingIsLost_ShouldSayToStoreItAgain()
  {
    await ProtectedSecretStore.Open(_data.Path).SetSecretAsync("jira-token", "value");
    Directory.Delete(Path.Combine(_data.Path, "keys"), recursive: true);

    var error = await Assert.ThrowsAsync<SecretUnreadableException>(() => ProtectedSecretStore.Open(_data.Path).GetSecretAsync("jira-token"));

    Assert.Contains("Store it again", error.Message);
  }

  [Theory]
  [InlineData("../jira-token")]
  [InlineData("Jira-Token")]
  [InlineData("")]
  [InlineData("-token")]
  public async Task SetSecretAsync_WhenTheNameIsNotASecretName_ShouldRefuse(string name) =>
    await Assert.ThrowsAsync<ArgumentException>(() => ProtectedSecretStore.Open(_data.Path).SetSecretAsync(name, "value"));

  [Fact]
  public async Task Remove_WhenStored_ShouldForgetItAndListOnlyTheOthers()
  {
    var store = ProtectedSecretStore.Open(_data.Path);
    await store.SetSecretAsync("jira-token", "a");
    await store.SetSecretAsync("bitbucket-token", "b");

    Assert.True(store.Remove("jira-token"));
    Assert.False(store.Remove("jira-token"));
    Assert.Equal(["bitbucket-token"], store.Names());
  }

  [Fact]
  public void Open_WhenCalled_ShouldMakeFoldersOnlyTheUserCanRead()
  {
    var store = ProtectedSecretStore.Open(_data.Path);

    if (!OperatingSystem.IsWindows())
    {
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(store.Directory));
    }

    Assert.Equal(Path.Combine(_data.Path, "secrets"), store.Directory);
  }

  [Fact]
  public async Task DemoMode_WhenSecretsAreProtected_ShouldReadThemFromTheStore()
  {
    using var app = new DemoApp { Secrets = "Protected" };
    await ProtectedSecretStore.Open(app.DataDirectory).SetSecretAsync("jira-token", "stored");

    var secrets = app.Services.GetRequiredService<ISecretProvider>();

    Assert.Equal("stored", await secrets.GetSecretAsync("jira-token"));
    Assert.Equal(DemoSecretProvider.StandInCopilotToken, await secrets.GetSecretAsync("copilot-token"));
  }

  [Fact]
  public async Task SetSecretAsync_WhenAnExpiryDateIsGiven_ShouldKeepItBesideTheSecretInPlainText()
  {
    var store = ProtectedSecretStore.Open(_data.Path);

    await store.SetSecretAsync("jira-token", "value", new DateOnly(2027, 3, 1));

    Assert.Equal(new DateOnly(2027, 3, 1), store.ExpiryOf("jira-token"));
    Assert.Equal("2027-03-01", File.ReadAllText(Path.Combine(store.Directory, "jira-token.expires")));
    Assert.Equal(["jira-token"], store.Names());
  }

  [Fact]
  public async Task SetSecretAsync_WhenATokenIsReplacedWithoutADate_ShouldForgetTheOldTokensDate()
  {
    var store = ProtectedSecretStore.Open(_data.Path);
    await store.SetSecretAsync("jira-token", "old", new DateOnly(2027, 3, 1));

    await store.SetSecretAsync("jira-token", "new");

    Assert.Null(store.ExpiryOf("jira-token"));
  }

  [Fact]
  public async Task Remove_WhenTheSecretHasAnExpiryDate_ShouldRemoveTheDateToo()
  {
    var store = ProtectedSecretStore.Open(_data.Path);
    await store.SetSecretAsync("jira-token", "value", new DateOnly(2027, 3, 1));

    store.Remove("jira-token");

    Assert.False(File.Exists(Path.Combine(store.Directory, "jira-token.expires")));
  }
}

/// <summary>QUAL-005, REQ-008 AC2: <c>Factory.Web secrets set|expires|remove|list</c>.</summary>
public sealed class SecretsCommandTests : IDisposable
{
  private readonly TempDirectory _data = new();
  private readonly StringWriter _output = new();
  private readonly StringWriter _error = new();

  public void Dispose() => _data.Dispose();

  private Task<int> Run(string input, params string[] args) => SecretsCommand.RunAsync(args, _data.Path, null, new StringReader(input), _output, _error);

  [Fact]
  public async Task RunAsync_WhenSettingFromStandardInput_ShouldStoreItAndListOnlyTheName()
  {
    Assert.Equal(0, await Run("  token-value  \n", "set", "jira-token"));
    Assert.Equal(0, await Run("", "list"));

    Assert.Equal("token-value", await ProtectedSecretStore.Open(_data.Path).GetSecretAsync("jira-token"));
    Assert.DoesNotContain("token-value", _output.ToString());
    Assert.EndsWith("jira-token" + Environment.NewLine, _output.ToString());
  }

  [Fact]
  public async Task RunAsync_WhenStandardInputIsEmpty_ShouldStoreNothing()
  {
    Assert.Equal(1, await Run("", "set", "jira-token"));

    Assert.Contains("No value", _error.ToString());
    Assert.Empty(ProtectedSecretStore.Open(_data.Path).Names());
  }

  [Fact]
  public async Task RunAsync_WhenRemoving_ShouldSayWhetherThereWasOne()
  {
    await Run("x\n", "set", "jira-token");

    Assert.Equal(0, await Run("", "remove", "jira-token"));
    Assert.Equal(1, await Run("", "remove", "jira-token"));
    Assert.Contains("There is no secret 'jira-token'", _output.ToString());
  }

  [Theory]
  [InlineData]
  [InlineData("get", "jira-token")]
  [InlineData("set")]
  public async Task RunAsync_WhenTheArgumentsAreWrong_ShouldPrintTheUsage(params string[] args)
  {
    Assert.Equal(2, await Run("", args));

    Assert.Contains(SecretsCommand.Usage, _error.ToString());
  }

  [Fact]
  public void Words_WhenConfigurationFollows_ShouldLeaveItOut() =>
    Assert.Equal(["set", "jira-token"], SecretsCommand.Words(["set", "jira-token", "--Factory:DataDirectory=/x", "y"]));

  [Fact]
  public void DataDirectory_WhenConfiguredRelative_ShouldBeResolvedAgainstTheContentRoot()
  {
    var configuration = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Factory:DataDirectory"] = "App_Data" }).Build();

    Assert.Equal(Path.Combine(_data.Path, "App_Data"), SecretsCommand.DataDirectory(configuration, _data.Path));
  }

  [Fact]
  public async Task RunAsync_WhenTheNameIsInvalid_ShouldSaySo()
  {
    Assert.Equal(2, await Run("x\n", "set", "../evil"));

    Assert.Contains("is not a secret name", _error.ToString());
  }

  [Fact]
  public async Task RunAsync_WhenSettingWithAnExpiryDate_ShouldRecordItAndListIt()
  {
    Assert.Equal(0, await Run("token-value\n", "set", "jira-token", "2027-03-01"));
    Assert.Equal(0, await Run("", "list"));

    Assert.Equal(new DateOnly(2027, 3, 1), ProtectedSecretStore.Open(_data.Path).ExpiryOf("jira-token"));
    Assert.EndsWith("jira-token  expires 2027-03-01" + Environment.NewLine, _output.ToString());
  }

  [Fact]
  public async Task RunAsync_WhenTheExpiryIsNotADate_ShouldStoreNothing()
  {
    Assert.Equal(2, await Run("token-value\n", "set", "jira-token", "1.3.2027"));

    Assert.Contains("'1.3.2027' is not a date yyyy-MM-dd", _error.ToString());
    Assert.Empty(ProtectedSecretStore.Open(_data.Path).Names());
  }

  [Fact]
  public async Task RunAsync_WhenRecordingTheExpiryOfAStoredToken_ShouldKeepTheTokenAndChangeTheDate()
  {
    await Run("token-value\n", "set", "jira-token");

    Assert.Equal(0, await Run("", "expires", "jira-token", "2027-03-01"));
    Assert.Equal(new DateOnly(2027, 3, 1), ProtectedSecretStore.Open(_data.Path).ExpiryOf("jira-token"));
    Assert.Equal(0, await Run("", "expires", "jira-token", "none"));

    var store = ProtectedSecretStore.Open(_data.Path);
    Assert.Null(store.ExpiryOf("jira-token"));
    Assert.Equal("token-value", await store.GetSecretAsync("jira-token"));
  }

  [Fact]
  public async Task RunAsync_WhenRecordingTheExpiryOfAMissingToken_ShouldRefuse()
  {
    Assert.Equal(1, await Run("", "expires", "jira-token", "2027-03-01"));

    Assert.Contains("There is no secret 'jira-token'", _error.ToString());
  }
}
