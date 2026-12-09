using Factory.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Factory.Tests.Web;

public sealed class ProductionModeTests
{
  [Fact]
  public void Startup_WhenModeIsProduction_ShouldFailUntilTheRealConnectorsExist()
  {
    using var data = new TempDirectory();
    using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
      b.UseSetting("Factory:Mode", "Production");
      b.UseSetting("Factory:DataDirectory", data.Path);
    });

    var error = Assert.Throws<InvalidOperationException>(() => app.Services);

    Assert.Contains("Only Demo mode is implemented", error.Message);
  }

  [Fact]
  public void Startup_WhenHostingIsServer_ShouldFailUntilWindowsAuthenticationExists()
  {
    using var data = new TempDirectory();
    using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
      b.UseSetting("Factory:Hosting", "Server");
      b.UseSetting("Factory:DataDirectory", data.Path);
      b.UseSetting("Factory:SchedulerEnabled", "false");
    });

    var error = Assert.Throws<InvalidOperationException>(() => app.Services);

    Assert.Contains("REQ-018", error.Message);
  }
}
