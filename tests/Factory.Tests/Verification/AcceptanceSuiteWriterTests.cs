using Factory.Core.Domain;
using Factory.Executors.Verification;
using Factory.Tests.Support;

namespace Factory.Tests.Verification;

/// <summary>REQ-qj87 AC2, AC3, AC6, AC8: writing the acceptance suite into a checkout and the generated project.</summary>
public sealed class AcceptanceSuiteWriterTests : IDisposable
{
  private readonly TempDirectory _repo = new();

  public void Dispose() => _repo.Dispose();

  private void Write(string path, string content)
  {
    var full = Path.Combine(_repo.Path, path);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.WriteAllText(full, content);
  }

  [Fact]
  public async Task WriteAsync_WhenThePatchPutAFileThere_ShouldOverwriteIt()
  {
    Write("tests/A/Steps/Generated/S.cs", "the agent's");

    await AcceptanceSuiteWriter.WriteAsync(_repo.Path, [new GeneratedFile { Path = "tests/A/Steps/Generated/S.cs", Content = "the factory's" }]);

    Assert.Equal("the factory's", File.ReadAllText(Path.Combine(_repo.Path, "tests/A/Steps/Generated/S.cs")));
  }

  [Fact]
  public Task WriteAsync_WhenAPathLeavesTheCheckout_ShouldRefuse() =>
    Assert.ThrowsAsync<InvalidOperationException>(() => AcceptanceSuiteWriter.WriteAsync(_repo.Path, [new GeneratedFile { Path = "../x.cs", Content = "" }]));

  [Fact]
  public void ReferencesReqnroll_WhenAProjectFileReferencesIt_ShouldBeTrueAndOtherwiseFalse()
  {
    Write("tests/A/A.csproj", "<Project><ItemGroup><PackageReference Include=\"Reqnroll.xUnit\" /></ItemGroup></Project>");
    Write("tests/B/B.csproj", "<Project />");

    Assert.Equal((true, false, false), (AcceptanceSuiteWriter.ReferencesReqnroll(_repo.Path, "tests/A"), AcceptanceSuiteWriter.ReferencesReqnroll(_repo.Path, "tests/B"), AcceptanceSuiteWriter.ReferencesReqnroll(_repo.Path, "tests/C")));
  }

  [Fact]
  public void TargetFrameworkOf_WhenOnlyDirectoryBuildPropsSetsIt_ShouldReadItThere()
  {
    Write("Directory.Build.props", "<Project><PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup></Project>");
    Write("src/P/P.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");

    Assert.Equal("net9.0", AcceptanceSuiteWriter.TargetFrameworkOf(_repo.Path, "src/P/P.csproj"));
  }

  [Fact]
  public void ProjectFile_WhenGenerated_ShouldTurnOffCentralPackagesAndReferenceTheProduct()
  {
    var project = AcceptanceSuiteWriter.ProjectFile(AcceptanceSuiteWriter.Relative("tests/Acceptance", "src/P/P.csproj"), "net10.0");

    Assert.Contains("<ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>", project, StringComparison.Ordinal);
    Assert.Contains("<ProjectReference Include=\"..\\..\\src\\P\\P.csproj\" />", project, StringComparison.Ordinal);
    Assert.Contains("<PackageReference Include=\"Reqnroll.xUnit\" Version=\"3.3.4\" />", project, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("S.cs(3,5): error CS1061: 'Thermostat' does not contain a definition for 'PressBoost'", true)]
  [InlineData("S.cs(3,5): error CS1061: 'Thermostat' does not contain a definition for 'PressBoost'\nS.cs(4,1): error CS1002: ; expected", false)]
  [InlineData("Build succeeded.", false)]
  public void OnlySeamMissing_WhenTheBuildFails_ShouldSayWhetherOnlyTheSeamIsMissing(string output, bool expected) =>
    Assert.Equal(expected, AcceptanceSuiteWriter.OnlySeamMissing(output, ["PressBoost"]));

  [Theory]
  [InlineData("S.cs(3,5): error CS1729: 'Thermostat' does not contain a constructor that takes 2 arguments", true)]
  [InlineData("S.cs(3,5): error CS7036: There is no argument given that corresponds to the required parameter 'at' of 'Thermostat.Boost(TimeOnly)'", true)]
  [InlineData("S.cs(3,5): error CS1061: 'Thermostat' does not contain a definition for 'Reset'", false)]
  [InlineData("S.cs(3,5): error CS1729: 'Clock' does not contain a constructor that takes 1 arguments", false)]
  public void OnlySeamMissing_WhenAConstructorOrOverloadOfASeamTypeIsMissing_ShouldCountAsTheSeam(string output, bool expected) =>
    Assert.Equal(expected, AcceptanceSuiteWriter.OnlySeamMissing(output, ["PressBoost"], ["Thermostat"]));

  [Fact]
  public void CompilerErrors_WhenTheBuildFails_ShouldListEachErrorOnce()
  {
    const string output = """
      S.cs(4,1): error CS1002: ; expected [/r/T.csproj]
      S.cs(4,1): error CS1002: ; expected [/r/T.csproj]
      S.cs(9,2): error CS0103: The name 'x' does not exist in the current context [/r/T.csproj]
      Build FAILED.
      """;

    Assert.Equal("CS1002: ; expected\nCS0103: The name 'x' does not exist in the current context", AcceptanceSuiteWriter.CompilerErrors(output));
  }
}
