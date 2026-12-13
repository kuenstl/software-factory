using System.IO.Compression;
using Factory.Core.Bundles;
using Factory.Core.Planning;
using Factory.Persistence;
using Factory.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of FactoryOwnedSteps.feature (REQ-qj87 AC24) for the plan and the run's prompt.</summary>
[Binding]
public sealed class FactoryOwnedFilesSteps(DemoContext demo)
{
  private IServiceProvider Services => demo.RequireApp().Services;

  [Then(@"^every prompt of the planning agent says never to change ([\w./-]+)$")]
  public void ThenThePlannerIsTold(string path)
  {
    var agent = Assert.IsType<RecordingPlanningAgent>(Services.GetRequiredService<IPlanningAgent>());
    Assert.NotEmpty(agent.Prompts);
    Assert.All(agent.Prompts, p => Assert.Contains(path, p.AcceptanceFiles ?? []));
  }

  [Then(@"^the run prompt of (ACME-\d+) says never to change ([\w./-]+)$")]
  public async Task ThenTheRunPromptSays(string key, string path)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.SingleAsync(r => r.TicketKey == key);
    using var zip = ZipFile.OpenRead(run.BundlePath!);
    using var reader = new StreamReader(zip.GetEntry(BundleFiles.Prompt)!.Open());
    var prompt = await reader.ReadToEndAsync();

    Assert.Contains("never change them", prompt, StringComparison.Ordinal);
    Assert.Contains($"- `{path}`", prompt, StringComparison.Ordinal);
  }
}
