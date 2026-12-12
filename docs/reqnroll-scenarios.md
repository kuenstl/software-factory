# Hidden scenarios with Reqnroll in your repository

The factory checks every run against hidden scenarios: Gherkin examples from the refinement that
the agent never sees (REQ-013). It runs them through **your repository's own Reqnroll step
definitions**, as they are on the base branch (ADR-0085). This page shows how to add Reqnroll to an
existing C# test project and what the factory expects. The demo repository
(`samples/demo-repo`) is set up this way.

## 1. Add Reqnroll to an existing test project

Add the Reqnroll package that matches the test framework the project already uses
(`docs/api-notes/reqnroll.md`):

| Test framework in the project | Package |
| --- | --- |
| xUnit v2 (`xunit` 2.8 or later) | `Reqnroll.xUnit` |
| xUnit v3 (`xunit.v3`) | `Reqnroll.xunit.v3` |
| NUnit | `Reqnroll.NUnit` |
| MSTest | `Reqnroll.MsTest` |

```bash
dotnet add tests/YourProduct.Tests package Reqnroll.xUnit
```

With central package management (`Directory.Packages.props`), add the version there instead:

```xml
<PackageVersion Include="Reqnroll.xUnit" Version="3.3.4" />
```

and only the reference in the test project:

```xml
<PackageReference Include="Reqnroll.xUnit" />
```

That is all the build needs: Reqnroll's MSBuild targets come with the package and turn `.feature`
files into tests at build time. Your existing tests keep running as before.

Then:

- Keep generated code out of git: add `*.feature.cs` to `.gitignore`, or set
  `<ReqnrollUseIntermediateOutputPathForCodeBehind>true</ReqnrollUseIntermediateOutputPathForCodeBehind>`
  in the project (Reqnroll 3.3 or later) so the files go under `obj/`.
- Reqnroll suggests a separate project for BDD scenarios. That works as well: create an xUnit
  project, reference the product, add the package, and point `Factory:Scenarios:Project` at it.
  One project is simpler; a separate one keeps the step definitions apart.
- Try it before you push. `dotnet test` should still pass, and no new tests should appear until a
  `.feature` file is added.

## 2. Write step definitions for your scenarios' steps

Put the `[Binding]` classes in one folder, `Steps/` by default:

```csharp
using System.Globalization;
using Reqnroll;

namespace YourProduct.Tests.Steps;

[Binding]
public sealed class ThermostatSteps
{
    private Thermostat _thermostat = new(20.0);
    private TimeOnly _time = new(12, 0);

    [StepDefinition(@"^a (?:thermostat with a )?target of (\d+(?:\.\d+)?) °C$")]
    public void GivenATarget(string celsius) =>
        _thermostat = new Thermostat(double.Parse(celsius, CultureInfo.InvariantCulture));

    [StepDefinition(@"^(?:it is|the time is) (\d{1,2}):(\d{2})$")]
    public void WhenItIs(int hour, int minute) => _time = new TimeOnly(hour, minute);

    [StepDefinition(@"^the effective target is (\d+(?:\.\d+)?) °C$")]
    public void ThenTheEffectiveTargetIs(string celsius) =>
        Assert.Equal(double.Parse(celsius, CultureInfo.InvariantCulture), _thermostat.EffectiveTarget(_time));
}
```

- **Use `[StepDefinition]`.** The refinement writes each example as "Given …, when …, then …"
  from the team's own words, so a phrase can end up under a different keyword. `[Given]`, `[When]`
  and `[Then]` match only their own keyword.
- **Match the phrases the refinement uses.** The draft's check against today's code lists every
  step without a step definition. Add a definition for it, or reword the rule's example to a phrase
  that already has one.
- **Parse numbers with the invariant culture**, or take them as `int`/`double` parameters.
- Reqnroll creates a new instance of the class for each scenario, so fields are per-scenario state.
  Share state between several classes with context injection.

## 3. New behaviour: steps and a stub first, on the base branch

Verification uses the step definitions **as the base commit has them**. It puts the `Steps` folder
back before the hidden scenarios run, and a patch that changes the folder is a high-risk zone
(`factory/risk-zones.yaml`). The agent cannot change what it is checked against.

So for a ticket that adds behaviour (say, a Boost button), commit this to the base branch
**before approving the spec**:

1. The smallest API the steps need, as a stub:
   ```csharp
   public void Boost(TimeOnly at) => throw new NotImplementedException("THERMOSTAT-16");
   ```
2. The step definitions that call it:
   ```csharp
   [StepDefinition(@"^Boost is pressed at (\d{1,2}):(\d{2})$")]
   public void WhenBoostIsPressedAt(int hour, int minute) => _thermostat.Boost(new TimeOnly(hour, minute));

   [StepDefinition(@"^Boost is pressed$")]
   public void WhenBoostIsPressed() => _thermostat.Boost(_time);
   ```

Then run **Check against today's code** on the draft. Approval needs it (ADR-k99k). Each scenario
should say "fails today". A step still listed as "a step has no binding" blocks approval (ADR-0081).

## 4. Tell the factory where they are

```json
"Factory": {
  "Scenarios": {
    "Runner": "Reqnroll",
    "Project": "tests/YourProduct.Tests",
    "Steps": "tests/YourProduct.Tests/Steps"
  }
}
```

Both paths are relative to the repository root. `Runner` is `Reqnroll` by default.
`StepBindings` keeps the old runner, which only knows the demo thermostat.

## 5. Tell the agents

Add a line to your repository's `AGENTS.md` (or the equivalent your agents read):

```markdown
- Never change `tests/YourProduct.Tests/Steps/`: the step definitions the factory checks runs with.
```

## How a run is checked

The factory writes each hidden feature, tagged `@factory-hidden`, into
`<Project>/FactoryHidden/F001/…` in a throwaway checkout and runs:

```bash
dotnet test <Project> --filter Category=factory-hidden --logger "trx;LogFileName=hidden.trx"
```

It reads each scenario's result from the TRX file:

- **passes** or **fails**: the scenario ran.
- **unbound**: Reqnroll found no step definition for a step ("No binding for the step: …").
- **did not run**: the project did not build, or there was no result.

Your own CI never sees these files.
