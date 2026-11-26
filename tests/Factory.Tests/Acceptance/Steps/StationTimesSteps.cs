using System.Net;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of StationTimes.feature (REQ-019).</summary>
[Binding]
public sealed class StationTimesSteps(DemoContext demo)
{
  private string _html = "";

  [When("I open the station times page")]
  public async Task WhenIOpenTheStationTimesPage()
  {
    var response = await demo.RequireApp().CreateClient().GetAsync("/stations");
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    _html = await response.Content.ReadAsStringAsync();
  }

  [Then("the station {word} shows a median lead time of {string}")]
  public void ThenTheStationShows(string station, string lead) =>
    Assert.EndsWith($"<td class=\"num\" data-label=\"Median lead time\">{lead}</td>", Row(station).TrimEnd());

  [Then("the station {word} is the bottleneck")]
  public void ThenTheStationIsTheBottleneck(string station)
  {
    Assert.Contains("Bottleneck", Row(station));
    Assert.Single(System.Text.RegularExpressions.Regex.Matches(_html, ">Bottleneck<"));
  }

  [Then("the station times page says there are no finished runs yet")]
  public void ThenThePageSaysNoFinishedRuns() => Assert.Contains("No finished runs yet.", _html);

  private string Row(string station)
  {
    var start = _html.IndexOf($"data-station=\"{station}\"", StringComparison.Ordinal);
    Assert.True(start >= 0, $"no row for station {station}");
    var row = _html[start..];
    return row[..row.IndexOf("</tr>", StringComparison.Ordinal)];
  }
}
