using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Executors.BuildAgent;

namespace Factory.Executors.Fake;

/// <summary>
/// The build agent of demo mode (REQ-001, REQ-014): does what <c>agent/factory-ai-run.sh</c>
/// does on a real agent, without an agent. It redeems the one-time bundle link (in process, where a
/// real build downloads it), takes the FakeExecutor's canned patch for the ticket and prompt version,
/// and returns the artifacts the script publishes.
/// </summary>
public sealed class DemoTeamCityAgent(BundleLinks links)
{
  /// <returns>Whether the build succeeded, and its artifacts.</returns>
  public async Task<(bool Succeeded, IReadOnlyDictionary<string, byte[]> Artifacts)> RunAsync(IReadOnlyDictionary<string, string> parameters, IReadOnlyCollection<string> passwordNames, CancellationToken ct = default)
  {
    var artifacts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    void Put(string path, string text) => artifacts[path] = Encoding.UTF8.GetBytes(text);

    if (!passwordNames.Contains(BuildAgentExecutor.TokenParameter))
    {
      Put("build.log", "No Copilot token; the agent did not start.");
      return (false, artifacts);
    }

    var url = parameters.GetValueOrDefault(BuildAgentExecutor.BundleUrlParameter) ?? "";
    var bundle = links.Redeem(url[(url.LastIndexOf('/') + 1)..]);
    if (bundle is null)
    {
      Put("build.log", "The bundle link was refused (used or expired).");
      return (false, artifacts);
    }

    using var zip = new ZipArchive(new MemoryStream(bundle.Zip), ZipArchiveMode.Read);
    string Entry(string name)
    {
      if (zip.GetEntry(name) is not { } entry)
      {
        return "";
      }

      using var reader = new StreamReader(entry.Open());
      return reader.ReadToEnd();
    }

    var manifest = JsonSerializer.Deserialize<RunManifest>(Entry("bundle/" + BundleFiles.Manifest), BundleFiles.Json)!;
    // A critic round starts from the run's change so far, as the script applies it (REQ-mj26 AC4).
    var canned = await new FakeExecutor().ExecuteAsync(new ContextBundle("", "", "", "", [], manifest), new WorkspaceInfo("", "", "", "", Entry(AgentFiles.StartPatch)), ct);

    Put(AgentFiles.AgentExitCode, "0\n");
    Put(AgentFiles.Patch, canned.Patch);
    Put(AgentFiles.RunReport, $"## Summary\n\n{canned.Report.Summary} (demo TeamCity agent)\n\n## Open questions\n\n{Bullets(canned.Report.OpenQuestions)}\n\n## Steps taken\n\n{Bullets(canned.Report.StepsTaken)}\n");
    Put(AgentFiles.Trajectory, string.Join('\n', canned.Trajectory) + "\n");
    Put(AgentFiles.Usage, JsonSerializer.Serialize(new { models = new[] { new { model = "demo", inputTokens = 8_000, outputTokens = 2_600 } } }));
    if (canned.Status == ExecutionStatus.Succeeded)
    {
      Put(AgentFiles.TestOutput, $"Passed!  - Failed:     0, Passed:     {canned.Tests.Passed}, Skipped:     0, Total:     {canned.Tests.Passed}\n");
      Put(AgentFiles.TestExitCode, "0\n");
    }

    return (true, artifacts);
  }

  private static string Bullets(IReadOnlyList<string> items) => items.Count == 0 ? "- None" : string.Join('\n', items.Select(i => "- " + i));
}
