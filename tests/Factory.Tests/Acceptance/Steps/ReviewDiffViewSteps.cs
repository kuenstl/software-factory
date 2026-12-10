using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of ReviewDiffView.feature (REQ-026 AC7, AC10): the review API gives the diff view of the
/// Svelte board what it needs. The board itself is tested with Vitest (<c>ui/src/lib/diff.test.ts</c>).
/// </summary>
[Binding]
public sealed partial class ReviewDiffViewSteps(DemoContext demo)
{
  [Then("every hunk in the response starts with its old and new line numbers")]
  public async Task ThenEveryHunkStartsWithItsLineNumbers()
  {
    var hunks = (await BoardAsync()).SelectMany(e => e.Review?.Hunks ?? []).ToList();
    Assert.NotEmpty(hunks);
    Assert.All(hunks, h => Assert.Matches(HunkHeader(), h.Diff.Split('\n')[0]));
  }

  [Then("the response has kept findings")]
  public async Task ThenTheResponseHasKeptFindings() =>
    Assert.NotEmpty((await BoardAsync()).SelectMany(e => e.Findings));

  [Then("every kept finding in the response names a new line of its hunk")]
  public async Task ThenEveryFindingNamesALineOfItsHunk()
  {
    foreach (var entry in await BoardAsync())
    {
      // A finding of an earlier review points outside the hunks; the board shows it apart (REQ-007 AC11).
      var hunks = entry.Review!.Hunks;
      Assert.All(entry.Findings.Where(f => f.HunkIndex >= 0 && f.HunkIndex < hunks.Count), f =>
      {
        var hunk = hunks[f.HunkIndex];
        Assert.Equal(hunk.FilePath, f.FilePath);
        Assert.Contains(f.Line, NewLines(hunk.Diff));
      });
    }
  }

  [Then("every pull request in the response names ACME-101 and the prompt version and night of its run")]
  public async Task ThenEveryPullRequestNamesItsRun()
  {
    var board = await BoardAsync();
    Assert.NotEmpty(board);
    Assert.All(board, e =>
    {
      Assert.Equal("ACME-101", e.TicketKey);
      Assert.False(string.IsNullOrEmpty(e.PromptVersion));
      Assert.NotNull(e.Night);
    });
  }

  [Then("the response has a pull request for implement-ticket v1 and one for v2")]
  public async Task ThenTheResponseHasBothVersions() =>
    Assert.Equal(["v1", "v2"], (await BoardAsync()).Select(e => e.PromptVersion!).Order());

  /// <summary>The new file's line numbers of a hunk's context and added lines.</summary>
  private static List<int> NewLines(string diff)
  {
    var lines = diff.Replace("\r", "").Split('\n');
    var next = int.Parse(HunkHeader().Match(lines[0]).Groups["new"].Value);
    var numbers = new List<int>();
    foreach (var line in lines.Skip(1))
    {
      if (line.StartsWith(' ') || line.StartsWith('+'))
      {
        numbers.Add(next++);
      }
    }

    return numbers;
  }

  private List<BoardEntryDto>? _board;

  private async Task<List<BoardEntryDto>> BoardAsync()
  {
    if (_board is not null)
    {
      return _board;
    }

    Assert.True(demo.Response!.IsSuccessStatusCode, $"status {(int)demo.Response.StatusCode}");
    await demo.Response.Content.LoadIntoBufferAsync();
    return _board = (await demo.Response.Content.ReadFromJsonAsync<List<BoardEntryDto>>(WebApiSteps.Json))!;
  }

  [GeneratedRegex(@"^@@ -(?<old>\d+)(?:,\d+)? \+(?<new>\d+)(?:,\d+)? @@")]
  private static partial Regex HunkHeader();
}
