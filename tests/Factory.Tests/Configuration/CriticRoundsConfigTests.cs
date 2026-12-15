using Factory.Core.Configuration;
using Factory.Tests.Support;

namespace Factory.Tests.Configuration;

/// <summary>REQ-mj26 AC1: <c>criticRounds</c> per run type and the prompt <c>review/fix-critics.md</c>.</summary>
public sealed class CriticRoundsConfigTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();

  public void Dispose() => _copy.Dispose();

  [Fact]
  public async Task LoadAsync_WhenValid_ShouldGiveImplementTicketTwoRoundsAndTheFixPrompt()
  {
    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.Equal(2, config.RunType("implement-ticket").CriticRounds);
    Assert.Equal(0, config.RunType("fix-review").CriticRounds);
    Assert.Contains("{{findings}}", config.CriticFixPrompt);
    Assert.Contains("{{changeDiff}}", config.CriticFixPrompt);
  }

  [Theory]
  [InlineData(4, "criticRounds 4 must be from 0 to 3")]
  [InlineData(-1, "criticRounds -1 must be from 0 to 3")]
  public async Task LoadAsync_WhenCriticRoundsAreOutOfRange_ShouldReportAProblem(int rounds, string message)
  {
    _copy.Replace("run-types.yaml", "criticRounds: 2", $"criticRounds: {rounds}");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Contains($"run type implement-ticket: {message}", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenAReportRunTypeHasCriticRounds_ShouldReportAProblem()
  {
    _copy.Replace("run-types.yaml", "    prompt: tech-debt-scan\n", "    prompt: tech-debt-scan\n    criticRounds: 1\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Contains("run type tech-debt-scan: criticRounds needs a verified run", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenTheReviewFixRunTypeHasCriticRounds_ShouldReportAProblem()
  {
    _copy.Replace("run-types.yaml", "    prompt: fix-review\n", "    prompt: fix-review\n    criticRounds: 1\n");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Contains("run type fix-review: criticRounds is not for the reviewFixRunType", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenTheFixPromptIsMissing_ShouldNameItForTheRunTypeThatNeedsIt()
  {
    File.Delete(_copy.PathOf(FactoryConfigLoader.CriticFixPromptFile));

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Contains("run type implement-ticket: criticRounds needs review/fix-critics.md", problem.Message);
  }

  [Fact]
  public async Task LoadAsync_WhenNoRunTypeHasRoundsAndTheFixPromptIsMissing_ShouldFindNoProblem()
  {
    _copy.Replace("run-types.yaml", "    criticRounds: 2\n", "");
    File.Delete(_copy.PathOf(FactoryConfigLoader.CriticFixPromptFile));

    var config = (await _copy.LoadAsync()).RequireValid();

    Assert.Null(config.CriticFixPrompt);
  }

  [Fact]
  public async Task LoadAsync_WhenTheFixPromptLacksASection_ShouldNameTheFile()
  {
    _copy.Replace(FactoryConfigLoader.CriticFixPromptFile, "## When blocked", "## Something else");

    var problem = Assert.Single((await _copy.LoadAsync()).Problems);

    Assert.Equal(FactoryConfigLoader.CriticFixPromptFile, problem.File);
    Assert.Contains("missing section \"## When blocked\"", problem.Message);
  }
}
