using System.Reflection;
using Factory.Connectors.Fakes;
using Factory.Core.Execution;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using System.Xml.Linq;

namespace Factory.Tests.Architecture;

/// <summary>
/// The dependency rules of docs/architecture.md, checked on the compiled
/// assemblies. The executor rule is the core security property (QUAL-001).
/// </summary>
public class ArchitectureTests
{
  private static readonly Assembly Core = typeof(IExecutor).Assembly;
  private static readonly Assembly Connectors = typeof(InMemoryJira).Assembly;
  private static readonly Assembly Executors = typeof(FakeExecutor).Assembly;
  private static readonly Assembly Persistence = typeof(FactoryDbContext).Assembly;

  [Fact]
  public void Core_WhenCompiled_ShouldReferenceNoOtherFactoryAssemblyAndNoInfrastructure()
  {
    var forbidden = References(Core).Where(n => n.StartsWith("Factory.", StringComparison.Ordinal)
      || n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
      || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));

    Assert.Empty(forbidden);
  }

  [Fact]
  public void Core_WhenCompiled_ShouldDependOnlyOnTheBaseLibraryAndYamlDotNet()
  {
    // YamlDotNet reads factory/*.yaml (ADR-0008); anything else belongs outside Core.
    var others = References(Core).Where(n => !n.StartsWith("System", StringComparison.Ordinal) && n is not ("netstandard" or "YamlDotNet"));

    Assert.Empty(others);
  }

  [Fact]
  public void Executors_WhenCompiled_ShouldNotReferenceConnectorsOrPersistence()
  {
    // An executor never holds Jira, Bitbucket or TeamCity tokens, so it never sees a connector (QUAL-001).
    Assert.DoesNotContain(Connectors.GetName().Name, References(Executors));
    Assert.DoesNotContain(Persistence.GetName().Name, References(Executors));
  }

  [Fact]
  public void Connectors_WhenCompiled_ShouldNotReferenceExecutorsOrPersistence()
  {
    Assert.DoesNotContain(Executors.GetName().Name, References(Connectors));
    Assert.DoesNotContain(Persistence.GetName().Name, References(Connectors));
  }

  [Theory]
  [InlineData("Factory.Core", new string[0])]
  [InlineData("Factory.Executors", new[] { "Factory.Core" })]
  [InlineData("Factory.Connectors", new[] { "Factory.Core" })]
  [InlineData("Factory.Persistence", new[] { "Factory.Core" })]
  public void ProjectReferences_WhenDeclared_ShouldFollowTheLayering(string project, string[] allowed)
  {
    // Also catches a reference that the compiler drops because no type of it is used yet.
    var csproj = XDocument.Load(RepositoryRoot.Combine("src", project, project + ".csproj"));
    var referenced = csproj.Descendants("ProjectReference")
      .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')))
      .Order();

    Assert.Equal(allowed.Order(), referenced);
  }

  private static IEnumerable<string> References(Assembly assembly) =>
    assembly.GetReferencedAssemblies().Select(a => a.Name ?? "");
}
