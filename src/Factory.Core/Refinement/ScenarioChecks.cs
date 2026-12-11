using System.Security.Cryptography;
using System.Text;
using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>
/// The ready check against today's code (REQ-002 AC22, ADR-0050): only a stored check of the draft's
/// current hidden scenarios counts, and it blocks a draft that would change nothing, or, for a
/// refactoring, one whose scenarios do not describe today's behaviour.
/// </summary>
public static class ScenarioChecks
{
  public const string SomeScenarioFails = "A hidden scenario fails on today's code";
  public const string EveryScenarioPasses = "Every hidden scenario passes on today's code";

  /// <summary>Identifies a set of hidden scenarios by their file names and contents.</summary>
  public static string Hash(IEnumerable<HiddenScenario> scenarios)
  {
    var text = string.Join("\n\0\n", scenarios.Select(s => s.FileName + "\n" + s.Content));
    return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
  }

  /// <summary>The stored check, when it ran on the draft's current hidden scenarios; else <c>null</c>.</summary>
  public static ScenarioCheck? Current(Domain.Refinement refinement) =>
    refinement.ScenarioCheck is { } check && check.ScenariosHash == Hash(refinement.HiddenScenarios) ? check : null;

  /// <summary>The ready check a current check adds to the Definition of Ready; <c>null</c> without one.</summary>
  public static ReadyCheck? Ready(Domain.Refinement refinement)
  {
    if (Current(refinement) is not { } check)
    {
      return null;
    }

    return refinement.Refactoring
      ? new ReadyCheck(EveryScenarioPasses, !check.Outcomes.Any(o => o.Ran && !o.Passed))
      : new ReadyCheck(SomeScenarioFails, check.Outcomes.Count == 0 || check.Outcomes.Any(o => !(o.Ran && o.Passed)));
  }
}
