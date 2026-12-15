# Hidden scenarios with Reqnroll in your repository

The factory can check every run against hidden scenarios: Gherkin examples from the refinement that
the agent never sees (REQ-013). They are off by default; turn them on with `Factory:Scenarios:Hidden`
(section 4). It runs them through **your repository's own Reqnroll step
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

## 3. New behaviour: the factory writes the steps (ADR-phw6)

You no longer write steps for new behaviour before approval. **Check against today's code** first
asks a step writer for step definitions of every hidden step your repository cannot bind yet. It
reuses your steps where they match, calls existing code where it can, and otherwise names the
smallest new code it needs: the **code seam**, for example `Thermostat.Boost(TimeOnly at)`. The
draft shows the generated steps and the seam; the spec gets a "Code seam" section, so the agent
adds exactly those methods.

- With a Reqnroll project (`Factory:Scenarios:Project`), the steps go to
  `<Steps>/Generated/<Key>Steps.cs`.
- Without one, the factory uses `Factory:Scenarios:FactoryProject` (`tests/Acceptance` by default)
  and generates that project (xUnit v2, Reqnroll.xUnit 3.3.4, central package management off for
  the project), referencing your product project. Sections 1 and 2 are then optional.

Verification writes the stored steps into the checkout over anything the patch put there, so the
agent still cannot change what grades it. After verification the pull request gets a second
commit, "Acceptance scenarios for <key>", with the visible and hidden feature files under
`<project>/Features/<key>/`, the steps and, the first time, the generated project. Once merged
they are your repository's own; add the project to your solution if your test command should run it.

While the seam is missing, the hidden scenarios cannot build, so Reqnroll cannot say which steps it
would leave undefined. The check then matches each step against the expressions of the test
project's step definitions itself (ADR-38wx). A step that none of them matches word for word, such as "a
thermostat with a set target of 20 °C" against `^a (?:thermostat with a )?target of (\d+) °C$`, reads
"No binding for the step" and blocks approval. The step writer gets those steps back and writes them,
at most twice.

When the generated steps do not build on today's code for a reason other than the seam, the
check gives the step writer the compiler's errors and runs again, at most twice (ADR-5qcp); the
draft says when it did. Warnings in the generated steps are turned off, so a repository that
treats warnings as errors builds them.

In real mode the factory starts the check itself once the draft has been quiet for
`Factory:Scenarios:AutoCheckQuietSeconds` (20 by default), once per version of the hidden
scenarios; the draft shows its step, the elapsed time and Cancel. Set `Factory:Scenarios:AutoCheck`
to `false` to keep the button only, or to `true` to have it in demo mode as well (ADR-mj3n).

Writing steps yourself still works, and the draft lists what to do for a step the writer could not
write: commit the step and a stub of the API it calls to the base branch, then check again.

Hidden scenarios are off unless `Factory:Scenarios:Hidden` is `true` (`Factory__Scenarios__Hidden=true`
as an environment variable). Leave them off, or set it back to `false`, for a workshop or while the
step definitions keep failing. Every example is then visible to the agent, nothing is checked against today's code, no
step definitions are written, runs are graded by their test command alone, and the pull request
carries only the agent's change (REQ-038 AC10, ADR-xj9m).

## 4. Tell the factory where they are

```json
"Factory": {
  "Scenarios": {
    "Hidden": true,
    "Runner": "Reqnroll",
    "Project": "tests/YourProduct.Tests",
    "Steps": "tests/YourProduct.Tests/Steps",
    "FactoryProject": "tests/Acceptance"
  }
}
```

`Hidden` turns the hidden scenarios on; without it they are off (ADR-xj9m). The paths are relative to the repository root; `FactoryProject` is used only while `Project` does not reference Reqnroll. `Runner` is `Reqnroll` by default.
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
