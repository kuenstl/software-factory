using Factory.Core.Bundles;

namespace Factory.Tests.Support;

/// <summary>Minimal bundles for executor tests (bundle creation itself is milestone 3).</summary>
public static class TestBundles
{
  public static ContextBundle For(string ticketKey, int runId = 1) => new(
    Directory: "unused",
    Task: $"# {ticketKey}",
    Spec: "",
    Prompt: "",
    ImpactFiles: ["src/Acme.Thermostat/Thermostat.cs"],
    Manifest: new RunManifest(
      runId,
      ticketKey,
      "implement-ticket",
      "v1",
      AllowedTools: ["read", "write", "shell(dotnet build)", "shell(dotnet test)"],
      DeniedTools: ["shell(git push)", "url"],
      ProtectedPaths: [".teamcity/", "AGENTS.md"],
      TestCommand: "dotnet test",
      Budget: new RunBudget(MaxTokens: 200_000, MaxPremiumRequests: null, Timeout: TimeSpan.FromMinutes(30)),
      FactoryConfigVersion: "test"));
}
