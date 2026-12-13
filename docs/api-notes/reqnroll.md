# Reqnroll (hidden scenarios in the product repository, ADR-0085)

`Reqnroll.xUnit` 3.3.4 (BSD-3-Clause), the version the factory's own acceptance tests use. Checked
against Reqnroll's documentation sources on GitHub (`reqnroll/Reqnroll`, branch `main`, `docs/`) and
by running it in a copy of the demo repository on 2026-12-12.

## Setup (documented)

- `docs/installation/setup-project.md`, "Setup an existing test project": add the package of the test
  framework the project already uses: `Reqnroll.xUnit` (xUnit v2, 2.8 or later), `Reqnroll.xunit.v3`
  (xUnit v3, Reqnroll 3.1 or later, `docs/integrations/xunit.md`), `Reqnroll.NUnit`, `Reqnroll.MsTest`
  or `Reqnroll.TUnit`. Mixing with unit tests in one project works; a separate project is recommended
  "for the sake of clarity".
- Code-behind `*.feature.cs` files are generated at build next to the feature files and should not be
  committed. From 3.3, `ReqnrollUseIntermediateOutputPathForCodeBehind=true` puts them under `obj/`.
- `docs/automation/step-definitions.md`: `[Given]`, `[When]`, `[Then]` match only their keyword;
  `[StepDefinition]` matches any of them. Methods live in classes marked `[Binding]`.
- `docs/automation/cucumber-expressions.md`: an expression that starts with `^` or ends with `$` is a
  regular expression; otherwise heuristics decide, `ExpressionType` forces one.
- `docs/installation/configuration.md`: `missingOrPendingStepsOutcome` (`Pending` by default,
  `Inconclusive`, `Ignore`, `Error`) decides how an undefined step ends the test; `stopAtFirstError`
  is `false` by default.

## Observed with Reqnroll.xUnit 3.3.4 (not documented)

- A tag on the feature becomes an xUnit trait `Category`: `dotnet test --filter Category=factory-hidden`
  runs only features tagged `@factory-hidden`.
- The generated class's namespace is the project's root namespace plus the feature's folder, e.g.
  `Acme.Thermostat.Tests.FactoryHidden.F002.SpikeOutlineFeature` (TRX `TestMethod/@className`).
- TRX `testName` is the scenario title for a scenario, and for an outline row the title followed by
  its arguments: `Night at <time>(time: "23:00", target: "17", __pickleIndex: "1", exampleTags: [])`.
  `__pickleIndex` counts the feature's scenarios and outline rows from 0, in file order.
- Two scenarios with the same title in one feature do not build ("Feature file already contains a
  scenario with name …").
- An undefined step fails the test with `Reqnroll.xUnit.ReqnrollPlugin.XUnitPendingStepException : Test
  pending: No matching step definition found for one or more steps.`; the standard output shows the
  step's line followed by `-> undefined: No matching step definition found for the step.`
- `ReqnrollScenarioRunner` relies on these. A result it cannot map counts as "no result", never as
  passed; a repository that sets `missingOrPendingStepsOutcome` to `Ignore` gets skipped tests, which
  do not pass either.

## The factory's generated test project (ADR-phw6)

When `Factory:Scenarios:Project` does not reference Reqnroll, `AcceptanceSuiteWriter` generates
`<FactoryProject>/<Name>.csproj` with the same packages and versions as the demo repository
(`samples/demo-repo/Directory.Packages.props`, built and run there): `Microsoft.NET.Test.Sdk`
18.12.0, `xunit` 2.9.3, `xunit.runner.visualstudio` 3.1.5, `Reqnroll.xUnit` 3.3.4. It sets
`ManagePackageVersionsCentrally` to `false` for itself, so the `Version` attributes build in a
repository with `Directory.Packages.props` (NuGet's documented per-project opt-out of central
package management; checked by building the generated project inside a copy of the demo
repository, which uses central package management, on 2026-12-12).

## Step matching, read without a build (REQ-qj87 AC17, ADR-38wx)

Checked against Reqnroll's source on GitHub (`reqnroll/Reqnroll`, branch `main`) on 2026-12-13:

- `Reqnroll/Bindings/BindingFactory.cs`: an attribute without an expression binds by method name; with
  `ExpressionType.Unspecified`, `CucumberExpressionDetector.IsCucumberExpression` decides.
- `Reqnroll/Bindings/CucumberExpressions/CucumberExpressionDetector.cs`: not a cucumber expression if it
  starts with `^` or ends with `$`; a cucumber expression if it has a placeholder `{\w*}`; otherwise a
  regular expression if it matches `(\([^\)]+[\*\+]\)|\.\*)` or `(\\\.|\\d\+)`; else a cucumber expression.
- `Reqnroll/Bindings/RegexFactory.cs`: a regular expression gets `^` and `$` where missing and is
  compiled with `RegexOptions.CultureInvariant` only, so it is case-sensitive.

`StepDefinitionScan` follows these rules. For cucumber expressions it knows `{int}`, `{word}`, `{string}`,
optional text `(…)` and `\` escapes; any other parameter matches any text, and an expression with an
alternative (`/`) matches every step.
