using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Review;

namespace Factory.Executors.Copilot;

/// <summary>
/// The reviewer backed by a Copilot session (REQ-007 AC3, AC4). Every call is a
/// new session with no tools at all: the reviewer only reads what the prompt
/// holds. The second pass gets the same data in reverse order and, when
/// configured, another model. All data is delimited as untrusted (QUAL-004).
/// </summary>
/// <remarks>UNVERIFIED: needs a Copilot login; checked by hand like the executor (docs/copilot-executor.md).</remarks>
public sealed class CopilotHunkReviewer(IAgentRuntime runtime, CopilotSdkOptions options, string workingDirectory) : IHunkReviewer
{
  private static readonly RunManifest NoTools = new(
    0, "", "review", "", AllowedTools: [], DeniedTools: [], ProtectedPaths: [], TestCommand: "",
    Budget: new RunBudget(40_000, 1, TimeSpan.FromMinutes(3)), FactoryConfigVersion: "");

  public async Task<HunkReview> ReviewAsync(HunkReviewRequest request, CancellationToken ct = default)
  {
    var host = new CollectingHost(new ToolPolicy(workingDirectory, NoTools));
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(NoTools.Budget.Timeout);
    var model = request.Pass == 2 ? options.ReviewSecondPassModel ?? options.Model : options.Model;
    await runtime.RunAsync(new AgentRequest(workingDirectory, Prompt(request), model), host, timeout.Token);
    return Parse(host.LastMessage);
  }

  internal static string Prompt(HunkReviewRequest request)
  {
    string[] parts =
    [
      UntrustedData.Wrap("hunk " + request.FilePath, request.Hunk),
      UntrustedData.Wrap("context", request.Context),
      UntrustedData.Wrap("spec section", request.SpecSection),
      UntrustedData.Wrap("acceptance criteria", string.Join('\n', request.AcceptanceCriteria)),
    ];
    var data = request.Pass == 2 ? parts.Reverse() : parts;
    return $$"""
      {{request.Instructions}}

      Answer with exactly one JSON object and nothing else:
      {"tier": "high|medium|low", "categories": ["bug risk|missing tests|spec deviation"], "findings": [{"line": <line in the new file>, "severity": "info|minor|major|critical", "reason": "<one sentence>", "category": "bug risk|missing tests|spec deviation"}]}
      Report no finding you cannot justify from the data below. Lines refer to the new file version.

      {{string.Join("\n\n", data)}}
      """;
  }

  internal static HunkReview Parse(string? message)
  {
    var text = message ?? "";
    var start = text.IndexOf('{');
    var end = text.LastIndexOf('}');
    if (start < 0 || end <= start)
    {
      return new HunkReview(null, [], []);
    }

    try
    {
      using var json = JsonDocument.Parse(text[start..(end + 1)]);
      var root = json.RootElement;
      RiskTier? tier = root.TryGetProperty("tier", out var t) && Enum.TryParse<RiskTier>(t.GetString(), true, out var parsed) ? parsed : null;
      var categories = Strings(root, "categories").Where(ReviewCategories.All.Contains).ToList();
      var findings = new List<ProposedFinding>();
      if (root.TryGetProperty("findings", out var list) && list.ValueKind == JsonValueKind.Array)
      {
        foreach (var f in list.EnumerateArray())
        {
          if (f.TryGetProperty("line", out var line) && line.TryGetInt32(out var number) && number > 0
            && f.TryGetProperty("severity", out var severity) && Enum.TryParse<FindingSeverity>(severity.GetString(), true, out var level)
            && f.TryGetProperty("reason", out var reason) && !string.IsNullOrWhiteSpace(reason.GetString()))
          {
            var category = f.TryGetProperty("category", out var c) && ReviewCategories.All.Contains(c.GetString()) ? c.GetString()! : ReviewCategories.BugRisk;
            findings.Add(new ProposedFinding(number, level, reason.GetString()!.Trim(), category));
          }
        }
      }

      return new HunkReview(tier, categories, findings);
    }
    catch (JsonException)
    {
      return new HunkReview(null, [], []);
    }
  }

  private static IEnumerable<string> Strings(JsonElement root, string name) =>
    root.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
      ? array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
      : [];

  private sealed class CollectingHost(ToolPolicy policy) : IAgentHost
  {
    public string? LastMessage { get; private set; }

    public ToolDecision Decide(ToolRequest request) => policy.Decide(request);

    public void ReportUsage(long inputTokens, long outputTokens, double premiumRequests)
    {
    }

    public void Record(string kind, string text)
    {
      if (kind == "assistant" && text.Trim().Length > 0)
      {
        LastMessage = text;
      }
    }
  }
}
