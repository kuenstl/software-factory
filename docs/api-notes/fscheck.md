# FsCheck (property tests, REQ-bgg8, ADR-9x4h)

`FsCheck.Xunit` 3.6.0 with `FsCheck` 3.6.0 (BSD-3-Clause). Checked against the package's nuspec on
nuget.org and the documentation sources on GitHub (`fscheck/FsCheck`, branch `master`,
`docs/RunningTests.fsx`) on 2026-12-12, and by building the property tests in this repository.

- Dependencies: `FsCheck` [3.6.0], `FSharp.Core` >= 5.0.2, `xunit.extensibility.execution`
  [2.4.1, 3.0.0): xUnit v2, the version the factory and the demo repository use.
- "You can now attribute tests with `PropertyAttribute` (a subclass of xUnit.net's `FactAttribute`).
  Unlike xUnit.net's facts, these methods can take arguments and should return a property. FsCheck
  will be used to generate and shrink the arguments." A method returning `bool` is a property too.
- `PropertyAttribute` properties used here: `MaxTest` (number of cases), `Arbitrary` (types with
  static members returning `Arbitrary<T>`).
- C# API (`FsCheck.Fluent`): `Prop.ForAll(arbitrary, body)`, `Gen`, `Arb.From(gen)`,
  `bool.ToProperty()`, `Property.When(condition)`, `.Label(text)`.
