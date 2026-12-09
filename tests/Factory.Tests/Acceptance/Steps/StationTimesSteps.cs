using System.Net.Http.Json;
using Factory.Core.Runs;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of StationTimes.feature (REQ-023): the station times as the page reads them from the API.</summary>
[Binding]
public sealed class StationTimesSteps(DemoContext demo)
{
  private StationReportDto? _report;

  [When("I open the station times page")]
  public async Task WhenIOpenTheStationTimesPage() =>
    _report = await demo.RequireApp().CreateClient().GetFromJsonAsync<StationReportDto>("/api/stations", WebApiSteps.Json);

  [Then("the station {word} shows a median lead time of {string}")]
  public void ThenTheStationShows(string station, string lead) => Assert.Equal(lead, Summary(station).MedianLead);

  [Then("the station {word} is the bottleneck")]
  public void ThenTheStationIsTheBottleneck(string station) => Assert.Equal(Enum.Parse<Station>(station), Report.Bottleneck);

  [Then("the station times page says there are no finished runs yet")]
  public void ThenThePageSaysNoFinishedRuns()
  {
    Assert.Empty(Report.Flows);
    Assert.Null(Report.Bottleneck);
  }

  private StationReportDto Report => _report ?? throw new InvalidOperationException("Open the station times page first.");

  private StationSummaryDto Summary(string station) =>
    Assert.Single(Report.Stations, s => s.Station == Enum.Parse<Station>(station));
}
