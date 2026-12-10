using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Support;

/// <summary>Station 2 for tests that need runs: writes the demo plan of an approved spec and approves it (REQ-034).</summary>
public static class PlanSteps
{
  public static async Task ApprovePlanAsync(IServiceProvider services, string ticketKey, string user = "dev")
  {
    var planning = services.GetRequiredService<PlanningService>();
    var plan = await planning.WriteAsync(ticketKey, user);
    await planning.ApproveAsync(plan.Id, user);
  }
}
