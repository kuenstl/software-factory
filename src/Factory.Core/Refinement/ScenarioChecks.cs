using System.Security.Cryptography;
using System.Text;
using Factory.Core.Domain;

namespace Factory.Core.Refinement;

/// <summary>
/// The ready check against today's code (REQ-002 AC22, ADR-0050): only a stored check of the draft's
/// current hidden scenarios counts, and it blocks a draft that would change nothing, or, for a
/// refactoring, one whose scenarios do not describe today's behaviour. A scenario with a step without a
/// binding blocks either way: verification would fail it whatever the change (ADR-0081).
/// </summary>
public static class ScenarioChecks
{
  public const string SomeScenarioFails = "A hidden scenario fails on today's code";
  public const string EveryScenarioPasses = "Every hidden scenario passes on today's code";
  public const string EveryStepBound = "Every hidden scenario step has a binding";
  public const string Checked = "The hidden scenarios are checked against today's code";

  /// <summary>Identifies a set of hidden scenarios by their file names and contents.</summary>
  public static string Hash(IEnumerable<FeatureFile> scenarios)
  {
    var text = string.Join("\n\0\n", scenarios.Select(s => s.FileName + "\n" + s.Content));
    return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
  }

  /// <summary>The stored check, when it ran on the draft's current hidden scenarios; else <c>null</c>.</summary>
  public static ScenarioCheck? Current(Domain.Refinement refinement) =>
    refinement.ScenarioCheck is { } check && check.ScenariosHash == Hash(refinement.HiddenScenarios) ? check : null;

  /// <summary>
  /// The ready checks the check against today's code adds to the Definition of Ready. Without a current check, a
  /// draft with hidden scenarios is not ready: "<see cref="Checked"/>" is not met (ADR-k99k).
  /// </summary>
  public static IReadOnlyList<ReadyCheck> Ready(Domain.Refinement refinement)
  {
    if (Current(refinement) is not { } check)
    {
      return refinement.HiddenScenarios.Count > 0 ? [new ReadyCheck(Checked, false)] : [];
    }

    return
    [
      refinement.Refactoring
        ? new ReadyCheck(EveryScenarioPasses, !check.Outcomes.Any(o => o.Ran && !o.Passed))
        : new ReadyCheck(SomeScenarioFails, check.Outcomes.Count == 0 || check.Outcomes.Any(o => !(o.Ran && o.Passed))),
      new ReadyCheck(EveryStepBound, !check.Outcomes.Any(o => o.Unbound)),
    ];
  }
}
