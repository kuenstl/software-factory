# Skill: characterisation tests before a refactoring

A characterisation test pins what the code does today, not what it should do. It is
the safety net for the restructuring that follows.

- Write the tests against the code as it is now, before you change anything. Use only
  its public API as it is today: the factory runs your test files on the unchanged code,
  and a test that does not build or pass there fails the run.
- Plain xUnit is enough; no snapshot or approval-testing library. Pin the output with
  `Assert.Equal`, one `[Theory]` row per case: `[InlineData(DayOfWeek.Monday, 7, 20.0)]`.
- Find the cases in the code: every branch, every boundary (the first and the last
  value of a range, one past it), empty and null inputs, and the errors it throws
  (`Assert.Throws<ArgumentOutOfRangeException>`).
- Pin odd results as they are. If a result looks like a bug, keep the test as it is
  and report the bug as an open question; do not fix it in a refactoring.
- For an object with many fields, compare it as JSON instead of field by field:
  serialize with `System.Text.Json` (`new JsonSerializerOptions { WriteIndented = true }`)
  and compare the text with a string literal in the test. Before that, replace or leave
  out values that change on every run, such as times and generated ids.
- Run the tests on the unchanged code and check that they pass. Only then restructure,
  in small steps, running every test after each one.
