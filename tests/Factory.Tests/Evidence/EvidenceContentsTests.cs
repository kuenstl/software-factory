using System.Text;
using System.Text.Json;
using Factory.Core.Domain;
using Factory.Core.Evidence;
using Factory.Core.Execution;
using Factory.Core.Outbound;

namespace Factory.Tests.Evidence;

/// <summary>REQ-j3p3 AC1, AC3, AC5: what goes into a run's evidence bundle.</summary>
public sealed class EvidenceContentsTests
{
  private const string Repo = "ACME/thermostat";
  private static readonly DateTimeOffset At = new(2026, 12, 15, 23, 0, 0, TimeSpan.Zero);

  private static Run Run(RunStatus status = RunStatus.Succeeded) => new()
  {
    Id = 7,
    TicketKey = "ACME-101",
    RunType = "implement-ticket",
    PromptVersion = "v2",
    Executor = "fake",
    Status = status,
    FactoryConfigCommit = "abc123",
  };

  private static RunResult Result() => new()
  {
    Status = ExecutionStatus.Succeeded,
    Patch = "diff --git a/x b/x\n",
    Summary = "Added night mode.",
    StepsTaken = ["Read Thermostat.cs", "Wrote\nthe test"],
    OpenQuestions = ["Which hours?"],
    ChangeNotes = [new ChangeNote("src/Thermostat.cs", "Night mode lowers the target.")],
    TokenUsage = [new TokenUsage { Source = "model", Tokens = 1200 }],
    Model = "model-x",
    Verified = true,
    TestCommand = "dotnet test",
    TestOutput = "Passed: 12",
    TestsPassed = 12,
    ScenariosPassed = 2,
    ScenariosTotal = 2,
    ScenarioFailures = [],
    GuardFindings = ["flag: touches src/"],
    Branch = "factory/ACME-101-7",
    PullRequestId = 3,
    BaseCommit = "base1",
  };

  private static AuditEntry Entry(long id, string action, string target) => new() { Id = id, At = At, Actor = "factory", Action = action, Target = target, Details = "d" };

  private static EvidenceInput Input(Run? run = null, RunResult? result = null, byte[]? bundle = null, byte[]? trajectory = null, IReadOnlyList<AuditEntry>? audit = null) =>
    new(run ?? Run(), result, Repo, "1.0.0", At, bundle, bundle is null ? null : "cafe", trajectory, audit ?? []);

  private static string Text(EvidenceContents contents, string path) => Encoding.UTF8.GetString(contents.Files.Single(f => f.Path == path).Content);

  [Fact]
  public void Of_WhenTheRunProducedEverything_ShouldHoldEveryFileAndMissNothing()
  {
    var contents = EvidenceContents.Of(Input(result: Result(), bundle: [1, 2, 3], trajectory: Encoding.UTF8.GetBytes("{}\n")));

    Assert.Equal(
      ["audit.jsonl", "context/run-7.zip", "context/run-7.zip.sha256", "outbound.json", "result/patch.diff", "result/run-report.md", "result/trajectory.jsonl", "result/usage.json", "verification/test-output.txt", "verification/verification.json"],
      contents.Files.Select(f => f.Path).Order(StringComparer.Ordinal));
    Assert.Empty(contents.Missing);
    Assert.Equal("cafe\n", Text(contents, "context/run-7.zip.sha256"));
    Assert.Equal(new EvidenceRun(7, "ACME-101", "implement-ticket", "fake", "v2", RunStatus.Succeeded, "abc123", "1.0.0", At), contents.Run);
  }

  [Fact]
  public void Of_WhenFilesHoldAgentOrRepositoryText_ShouldMarkThemUntrusted()
  {
    var contents = EvidenceContents.Of(Input(result: Result(), trajectory: [1]));

    Assert.Equal(
      ["result/patch.diff", "result/run-report.md", "result/trajectory.jsonl", "verification/test-output.txt"],
      contents.Files.Where(f => f.Untrusted).Select(f => f.Path).Order(StringComparer.Ordinal));
  }

  [Fact]
  public void Of_WhenTheRunEndedWithoutAnything_ShouldListWhatIsMissingWithTheReason()
  {
    var contents = EvidenceContents.Of(Input(Run(RunStatus.Cancelled)));

    Assert.Equal(
      [
        new MissingEvidence("context/run-7.zip", "The run ended before its context bundle was built."),
        new MissingEvidence("result/", "The run ended without a result."),
        new MissingEvidence("result/trajectory.jsonl", "The executor recorded no trajectory."),
      ],
      contents.Missing);
    Assert.Equal(["audit.jsonl", "outbound.json"], contents.Files.Select(f => f.Path).Order(StringComparer.Ordinal));
  }

  [Fact]
  public void Of_WhenThereIsNoPatchOrTestOutput_ShouldSayWhy()
  {
    var notVerified = Result();
    notVerified.Patch = "";
    notVerified.TestOutput = "";
    notVerified.Verified = false;
    var silent = Result();
    silent.TestOutput = "";

    Assert.Equal(
      [new MissingEvidence("result/patch.diff", "The run produced no patch."), new MissingEvidence("verification/test-output.txt", "Verification did not run.")],
      EvidenceContents.Of(Input(result: notVerified, bundle: [1], trajectory: [1])).Missing);
    Assert.Equal(
      [new MissingEvidence("verification/test-output.txt", "The test command wrote no output.")],
      EvidenceContents.Of(Input(result: silent, bundle: [1], trajectory: [1])).Missing);
  }

  [Fact]
  public void Of_WhenTheResultHasAReport_ShouldWriteItAsMarkdownWithOneLinePerItem()
  {
    var report = Text(EvidenceContents.Of(Input(result: Result())), "result/run-report.md");

    Assert.Equal(
      "# Run report\n\nAdded night mode.\n\n## Steps taken\n\n- Read Thermostat.cs\n- Wrote the test\n\n## Open questions\n\n- Which hours?\n\n## Changes\n\n- `src/Thermostat.cs`: Night mode lowers the target.\n",
      report);
  }

  [Fact]
  public void Of_WhenTheResultWasVerified_ShouldRecordTheChecksWithoutScenarioText()
  {
    var verification = JsonDocument.Parse(Text(EvidenceContents.Of(Input(result: Result())), "verification/verification.json")).RootElement;

    Assert.Equal(12, verification.GetProperty("tests").GetProperty("passed").GetInt32());
    Assert.Equal(2, verification.GetProperty("hiddenScenarios").GetProperty("passed").GetInt32());
    Assert.Equal("dotnet test", verification.GetProperty("testCommand").GetString());
    Assert.Equal("base1", verification.GetProperty("baseCommit").GetString());
    Assert.Equal("flag: touches src/", verification.GetProperty("patchGuard")[0].GetString());
    Assert.Equal("Succeeded", verification.GetProperty("status").GetString());
  }

  [Fact]
  public void Of_WhenTheRunUsedTokens_ShouldRecordTheModelAndUsage()
  {
    var usage = JsonDocument.Parse(Text(EvidenceContents.Of(Input(result: Result())), "result/usage.json")).RootElement;

    Assert.Equal("model-x", usage.GetProperty("model").GetString());
    Assert.Equal(1200, usage.GetProperty("tokens")[0].GetProperty("tokens").GetInt64());
  }

  [Fact]
  public void Of_WhenTheRunHadCriticRounds_ShouldWriteThemAndTheEscalationsAsUntrustedText()
  {
    var result = Result();
    result.CriticRounds =
    [
      new CriticRound { Round = 1, Kept = 1, SentToFix = 1, Outcome = "changed nothing", AgentNotes = "Left the test as it is.\n" },
      new CriticRound { Round = 0, Kept = 2, SentToFix = 1, Outcome = "reviewed" },
    ];
    result.Escalations = [new Escalation { FilePath = "src/Thermostat.cs", Line = 12, Category = "spec deviation", Finding = "Ends at 07:00.", Why = "about the spec or intent, not the code" }];

    var file = EvidenceContents.Of(Input(result: result)).Files.Single(f => f.Path == "verification/critic-rounds.json");

    Assert.True(file.Untrusted);
    var critics = JsonDocument.Parse(file.Content).RootElement;
    Assert.Equal(["reviewed", "changed nothing"], critics.GetProperty("rounds").EnumerateArray().Select(r => r.GetProperty("outcome").GetString()));
    Assert.Equal("Left the test as it is.", critics.GetProperty("rounds")[1].GetProperty("agentNotes")[0].GetString());
    var escalation = critics.GetProperty("escalations")[0];
    Assert.Equal(("src/Thermostat.cs", 12, "about the spec or intent, not the code"), (escalation.GetProperty("file").GetString(), escalation.GetProperty("line").GetInt32(), escalation.GetProperty("why").GetString()));
    Assert.DoesNotContain("Ends at 07:00.", Text(EvidenceContents.Of(Input(result: result)), "verification/verification.json"));
  }

  [Fact]
  public void Of_WhenTheRunHadNoCriticRounds_ShouldLeaveTheFileOutWithoutCallingItMissing()
  {
    var contents = EvidenceContents.Of(Input(result: Result(), bundle: [1], trajectory: [1]));

    Assert.DoesNotContain(contents.Files, f => f.Path == "verification/critic-rounds.json");
    Assert.Empty(contents.Missing);
  }

  [Fact]
  public void AuditOf_WhenTheLogHoldsOtherEntries_ShouldKeepTheRunsTicketBranchAndPullRequestOldestFirst()
  {
    var entries = new[]
    {
      Entry(5, OutboundWriter.PullRequestComment, $"{Repo} #3"),
      Entry(1, "run.start", "run 7"),
      Entry(2, "run.start", "run 8"),
      Entry(3, OutboundWriter.BranchPush, $"{Repo} factory/ACME-101-7"),
      Entry(4, "plan.approve", "ACME-101"),
      Entry(6, "plan.approve", "ACME-102"),
      Entry(7, OutboundWriter.BranchPush, $"{Repo} factory/ACME-101-8"),
    };

    var kept = EvidenceContents.AuditOf(entries, Run(), Result(), Repo);

    Assert.Equal([1L, 3, 4, 5], kept.Select(e => e.Id));
  }

  [Fact]
  public void AuditOf_WhenTheRunHasNoBranch_ShouldKeepOnlyTheRunAndTicket()
  {
    var targets = EvidenceContents.TargetsOf(Run(), null, Repo);

    Assert.Equal(["ACME-101", "run 7"], targets.Order(StringComparer.Ordinal));
  }

  [Fact]
  public void Of_WhenTheLogHasOutboundWrites_ShouldListThemInOutboundJsonFailedOnesToo()
  {
    var audit = new[]
    {
      Entry(1, "run.start", "run 7"),
      Entry(2, OutboundWriter.BranchPush, $"{Repo} factory/ACME-101-7"),
      Entry(3, OutboundWriter.PullRequest + ".failed", $"{Repo} factory/ACME-101-7"),
      Entry(4, OutboundWriter.JiraComment, "ACME-101"),
    };

    var contents = EvidenceContents.Of(Input(result: Result(), audit: audit));

    var outbound = JsonDocument.Parse(Text(contents, "outbound.json")).RootElement;
    Assert.Equal("factory/ACME-101-7", outbound.GetProperty("branch").GetString());
    Assert.Equal(3, outbound.GetProperty("pullRequestId").GetInt32());
    Assert.Equal([2L, 3, 4], outbound.GetProperty("writes").EnumerateArray().Select(w => w.GetProperty("id").GetInt64()));
    var lines = Text(contents, "audit.jsonl").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    Assert.Equal(4, lines.Length);
    Assert.Equal("run.start", JsonDocument.Parse(lines[0]).RootElement.GetProperty("action").GetString());
  }
}
