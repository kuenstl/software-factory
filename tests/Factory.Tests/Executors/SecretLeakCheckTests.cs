using Factory.Core.Secrets;

namespace Factory.Tests.Executors;

/// <summary>QUAL-005, ADR-0018: the factory refuses to publish its own secrets.</summary>
public class SecretLeakCheckTests
{
  private sealed class Secrets(Dictionary<string, string> values) : ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
      values.TryGetValue(name, out var value) ? Task.FromResult(value) : throw new SecretNotFoundException(name);
  }

  private static SecretLeakCheck Check(Dictionary<string, string> values, params string[] names) =>
    new([new Secrets(values)], names.Select(n => new GuardedSecret(n)));

  [Fact]
  public void Names_WhenSecretsRepeatOrAreEmpty_ShouldListEachNameOnce() =>
    Assert.Equal(["jira-token"], Check([], "jira-token", "jira-token", "").Names);

  [Fact]
  public async Task RequireNone_WhenNoProviderIsRegistered_ShouldAllowEveryText() =>
    await new SecretLeakCheck([], [new GuardedSecret("jira-token")]).RequireNoneAsync("comment", ["anything"]);

  [Fact]
  public async Task RequireNone_WhenEveryTextIsEmpty_ShouldNotReadTheSecrets() =>
    await new SecretLeakCheck([new Secrets(null!)], [new GuardedSecret("jira-token")]).RequireNoneAsync("comment", [null, ""]);

  [Fact]
  public async Task RequireNone_WhenTheSecretIsShorterThanTheMinimum_ShouldNotLookForIt() =>
    await Check(new() { ["jira-token"] = "short" }, "jira-token").RequireNoneAsync("comment", ["a short text"]);

  [Fact]
  public async Task RequireNone_WhenTheSecretIsNotConfigured_ShouldSkipIt() =>
    await Check([], "jira-token").RequireNoneAsync("comment", ["text"]);

  [Fact]
  public async Task RequireNone_WhenATextHoldsTheSecretInBase64_ShouldRefuse()
  {
    var encoded = Convert.ToBase64String("s3cret-value-123"u8.ToArray());

    var error = await Assert.ThrowsAsync<SecretLeakException>(() =>
      Check(new() { ["jira-token"] = "s3cret-value-123" }, "jira-token").RequireNoneAsync("comment", [$"see {encoded}"]));

    Assert.Equal("jira-token", error.SecretName);
  }
}
