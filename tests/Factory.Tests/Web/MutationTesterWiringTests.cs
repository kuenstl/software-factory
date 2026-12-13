using Factory.Core;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-bgg8 AC2: which mutation tester verification uses.</summary>
public class MutationTesterWiringTests
{
  [Fact]
  public void MutationTester_WhenNothingIsConfigured_ShouldRunStrykerFromTheToolManifest()
  {
    var options = new MutationOptions();

    Assert.IsType<StrykerMutationTester>(FactoryServiceCollectionExtensions.MutationTester(options));
    Assert.Equal(("dotnet stryker", "tests/Acme.Thermostat.Tests", TimeSpan.FromMinutes(20)), (options.Command, options.Project, options.Timeout));
  }

  [Fact]
  public void MutationTester_WhenItIsOff_ShouldRunNothing() =>
    Assert.IsType<NoMutationTesting>(FactoryServiceCollectionExtensions.MutationTester(new MutationOptions { Tester = MutationTesterKind.Off }));
}
