using Factory.Core.Health;

namespace Factory.Tests.Domain;

/// <summary>REQ-008 AC2: a token's state against its recorded expiry date.</summary>
public class TokenExpiryTests
{
  private static readonly DateOnly Today = new(2026, 12, 12);

  private static TokenExpiry Expiring(int inDays) => new("jira-token", "Jira", true, Today.AddDays(inDays));

  [Theory]
  [InlineData(15, TokenState.Valid)]
  [InlineData(14, TokenState.ExpiresSoon)]
  [InlineData(1, TokenState.ExpiresSoon)]
  [InlineData(0, TokenState.ExpiresSoon)]
  [InlineData(-1, TokenState.Expired)]
  public void StateOn_WhenTheTokenExpiresInSomeDays_ShouldWarnFourteenDaysBefore(int inDays, TokenState state)
  {
    Assert.Equal(state, Expiring(inDays).StateOn(Today));
    Assert.Equal(inDays, Expiring(inDays).DaysLeft(Today));
  }

  [Fact]
  public void StateOn_WhenNoDateWasRecorded_ShouldBeUnknown()
  {
    var token = new TokenExpiry("jira-token", "Jira", true, null);

    Assert.Equal((TokenState.Unknown, (int?)null, false), (token.StateOn(Today), token.DaysLeft(Today), token.NeedsRenewal(Today)));
  }

  [Theory]
  [InlineData(true, TokenState.Missing)]
  [InlineData(false, TokenState.Unknown)]
  public void StateOn_WhenTheTokenIsNotStored_ShouldBeMissingOnlyIfRequired(bool required, TokenState state)
  {
    Assert.Equal(state, new TokenExpiry("copilot-token", "Copilot", false, null, required).StateOn(Today));
  }

  [Theory]
  [InlineData(30, false)]
  [InlineData(10, true)]
  [InlineData(-2, true)]
  public void NeedsRenewal_WhenTheTokenExpiresSoonOrHasExpired_ShouldBeTrue(int inDays, bool renew)
  {
    Assert.Equal(renew, Expiring(inDays).NeedsRenewal(Today));
  }
}
