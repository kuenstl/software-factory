# Skill: property tests with FsCheck

- You cannot add a package. Write property tests only when the test project already references
  `FsCheck.Xunit` (look in its `.csproj` and in `Directory.Packages.props`). Without it, write
  example tests with `[Theory]` and `[InlineData]` instead, and say so in the run report.
- A property fits a rule that holds for a whole range of inputs: a value is always clamped, a
  round trip gives back what went in, an order is kept, a total never goes negative. Keep the
  examples from the spec as plain tests; add a property next to them, not instead of them.
- Write it as an xUnit test with `[Property]` from `FsCheck.Xunit`. The method takes the generated
  values as parameters and returns `bool` or an FsCheck `Property`. Name it like any other test:
  `Method_WhenCondition_ShouldResult`.
- Restrict inputs in the property, not with loops: `(condition).ToProperty().When(precondition)`
  from `FsCheck.Fluent`, or a parameter type such as `PositiveInt` or `NonEmptyString`.
- No randomness of your own, no clock, no files: FsCheck generates the inputs and shrinks a
  failure to the smallest one. A property that fails must fail for every run, not by chance.
- The factory mutation-tests the code you change: it changes your code in small ways and checks
  that a test fails. Assert the exact result, including the boundaries, so that a changed `<` or
  `+` is caught.
