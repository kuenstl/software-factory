// Manual check of the CopilotSdkExecutor (REQ-014, milestone 4). Needs a Copilot login.
//
//   dotnet run --project tools/Factory.CopilotCheck -- spike      one prompt in a scratch folder, every tool denied
//   dotnet run --project tools/Factory.CopilotCheck -- run        ACME-101 against samples/demo-repo
//
// Options: --cli <path to copilot>  --model <id>. Token: FACTORY_SECRET_COPILOT_TOKEN, else the logged-in user.
using System.Diagnostics;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

var mode = args.FirstOrDefault() ?? "spike";
var options = new CopilotSdkOptions { CliPath = Arg("--cli"), Model = Arg("--model") };
var runtime = new CopilotSdkRuntime(options, new EnvironmentSecrets());
var root = FindRepositoryRoot();
var scratch = Directory.CreateTempSubdirectory("factory-copilot-check-").FullName;
Console.WriteLine($"Working in {scratch}");

if (mode == "spike")
{
  // The smallest session: no tool may run, the agent only answers.
  var host = new PrintingHost(new ToolPolicy(scratch, new RunManifest(0, "SPIKE-1", "spike", "v1", [], [], [], "", new RunBudget(20_000, 2, TimeSpan.FromMinutes(2)), "spike")));
  using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
  await runtime.RunAsync(new AgentRequest(scratch, "Answer in one word: what is the capital of Austria?", options.Model), host, timeout.Token);
  return 0;
}

// Build the ACME-101 bundle from this repository's factory/ and run it against a git copy of samples/demo-repo.
var config = (await new FactoryConfigLoader(new Unversioned()).LoadAsync(Path.Combine(root, "factory"))).RequireValid();
var ticket = new Ticket
{
  Key = "ACME-101",
  Summary = "Night mode lowers the target temperature",
  Description = "At night the thermostat should save energy by heating less.",
  AcceptanceCriteria = ["Between 22:00 and 06:00 the effective target is 3 °C below the set target", "Outside those hours the set target applies"],
};
const string spec = "# Spec: ACME-101 — Night mode lowers the target temperature\n\n## Rules\n\n### Rule 1: The target is lowered at night\n\n- Given a target of 20 °C, when it is 23:00, then the effective target is 17 °C.\n\n### Rule 2: The set target applies by day\n\n- Given a target of 20 °C, when it is 12:00, then the effective target is 20 °C.\n";
var stored = new BundleStore(Path.Combine(scratch, "bundles")).Create(
  new BundleRequest(1, ticket, spec, ["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"], "implement-ticket", "v2"), config, []);

var source = Path.Combine(scratch, "source");
CopyFolder(Path.Combine(root, "samples", "demo-repo"), source);
Git(source, "init", "--quiet");
Git(source, "add", "-A");
Git(source, "-c", "user.name=check", "-c", "user.email=check@localhost", "commit", "--quiet", "-m", "demo repo");
var baseCommit = Git(source, "rev-parse", "HEAD").Trim();

var executor = new CopilotSdkExecutor(runtime, options, TimeProvider.System);
var result = await executor.ExecuteAsync(stored.Bundle, new WorkspaceInfo(Path.Combine(scratch, "workspace"), "main", baseCommit, source), CancellationToken.None);

Console.WriteLine($"\nStatus:   {result.Status}");
Console.WriteLine($"Tests:    {result.Tests.Passed} passed, {result.Tests.Failed} failed ({result.Tests.Command})");
Console.WriteLine($"Tokens:   {result.TokenUsage.Sum(t => t.Tokens)}   Duration: {result.Duration}");
Console.WriteLine($"Summary:  {result.Report.Summary}");
foreach (var question in result.Report.OpenQuestions) Console.WriteLine($"Question: {question}");
File.WriteAllText(Path.Combine(scratch, "patch.diff"), result.Patch);
File.WriteAllLines(Path.Combine(scratch, "trajectory.jsonl"), result.Trajectory);
Console.WriteLine($"\nPatch and trajectory: {scratch}");
return result.Status == ExecutionStatus.Succeeded ? 0 : 1;

string? Arg(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();

static string FindRepositoryRoot()
{
  var dir = new DirectoryInfo(AppContext.BaseDirectory);
  while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SoftwareFactory.slnx"))) dir = dir.Parent;
  return dir?.FullName ?? throw new InvalidOperationException("Run this from inside the software-factory repository");
}

static void CopyFolder(string from, string to)
{
  foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
  {
    var relative = Path.GetRelativePath(from, file);
    if (relative.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) continue;
    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(to, relative))!);
    File.Copy(file, Path.Combine(to, relative));
  }
}

static string Git(string dir, params string[] gitArgs)
{
  var start = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
  foreach (var a in gitArgs) start.ArgumentList.Add(a);
  using var process = Process.Start(start)!;
  var output = process.StandardOutput.ReadToEnd();
  process.WaitForExit();
  return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {gitArgs[0]}: {process.StandardError.ReadToEnd()}");
}

sealed class EnvironmentSecrets : ISecretProvider
{
  public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
    Environment.GetEnvironmentVariable("FACTORY_SECRET_" + name.ToUpperInvariant().Replace('-', '_')) is { Length: > 0 } value
      ? Task.FromResult(value)
      : throw new SecretNotFoundException(name);
}

sealed class Unversioned : IConfigVersionSource
{
  public Task<string> GetVersionAsync(string directory, CancellationToken ct = default) => Task.FromResult(IConfigVersionSource.Unversioned);
}

sealed class PrintingHost(ToolPolicy policy) : IAgentHost
{
  public ToolDecision Decide(ToolRequest request)
  {
    var decision = policy.Decide(request);
    Console.WriteLine($"[tool] {request.Kind} {request.Command ?? request.Path} -> {(decision.Allowed ? "allowed" : "denied")}: {decision.Reason}");
    return decision;
  }

  public void ReportUsage(long inputTokens, long outputTokens, double premiumRequests) =>
    Console.WriteLine($"[usage] in {inputTokens}, out {outputTokens}, premium {premiumRequests}");

  public void Record(string kind, string text) => Console.WriteLine($"[{kind}] {text}");
}
