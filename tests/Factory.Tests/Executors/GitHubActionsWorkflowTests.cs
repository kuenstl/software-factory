using Factory.Executors.BuildAgent;
using Factory.Tests.Support;
using YamlDotNet.RepresentationModel;

namespace Factory.Tests.Executors;

/// <summary>REQ-033: github-actions/factory-ai-run.yml fits what the executor dispatches and reads, and holds no token that pushes.</summary>
public class GitHubActionsWorkflowTests
{
  private static readonly YamlMappingNode Workflow = Load();

  private static YamlMappingNode Load()
  {
    var yaml = new YamlStream();
    yaml.Load(new StringReader(File.ReadAllText(RepositoryRoot.Combine("github-actions", "factory-ai-run.yml"))));
    return (YamlMappingNode)yaml.Documents[0].RootNode;
  }

  private static YamlMappingNode Map(YamlNode node, string key) => (YamlMappingNode)((YamlMappingNode)node)[key];

  private static IEnumerable<YamlMappingNode> Steps() =>
    ((YamlSequenceNode)Map(Map(Workflow, "jobs"), "ai-run")["steps"]).Children.Cast<YamlMappingNode>();

  [Fact]
  public void Inputs_WhenRead_ShouldBeTheExecutorsParametersWithUnderscores()
  {
    var inputs = Map(Map(Workflow, "on"), "workflow_dispatch")["inputs"];

    Assert.Equal(
      new[] { BuildAgentExecutor.BundleUrlParameter, BuildAgentExecutor.RunIdParameter }.Select(p => p.Replace('.', '_')).Order(),
      ((YamlMappingNode)inputs).Children.Keys.Select(k => k.ToString()).Order());
  }

  [Fact]
  public void Permissions_WhenRead_ShouldOnlyReadTheRepository()
  {
    var permissions = Map(Workflow, "permissions");

    Assert.Equal([("contents", "read")], permissions.Children.Select(p => (p.Key.ToString(), p.Value.ToString())));
  }

  [Fact]
  public void Checkout_WhenRead_ShouldNotKeepTheJobToken()
  {
    var checkout = Steps().Single(s => s.Children.TryGetValue("uses", out var uses) && uses.ToString().StartsWith("actions/checkout@", StringComparison.Ordinal));

    Assert.Equal("false", Map(checkout, "with")["persist-credentials"].ToString());
  }

  [Fact]
  public void CopilotToken_WhenRead_ShouldReachOnlyTheAgentStep()
  {
    var withToken = Steps().Where(s => s.Children.TryGetValue("env", out var env) && env.ToString().Contains("COPILOT_GITHUB_TOKEN", StringComparison.Ordinal)).ToList();

    Assert.Equal("bash .factory/agent/run.sh", Assert.Single(withToken)["run"].ToString());
  }

  [Fact]
  public void Artifact_WhenRead_ShouldBeTheFolderTheExecutorReads()
  {
    var upload = Steps().Single(s => s.Children.TryGetValue("uses", out var uses) && uses.ToString().StartsWith("actions/upload-artifact@", StringComparison.Ordinal));
    var with = Map(upload, "with");

    // The client lists a file of the artifact as "<name>/<path in the zip>": factory-out/patch.diff.
    Assert.Equal((AgentFiles.Folder.TrimEnd('/'), AgentFiles.Folder), (with["name"].ToString(), with["path"].ToString()));
  }
}
