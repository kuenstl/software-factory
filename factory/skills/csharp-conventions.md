# Skill: C# conventions of this repository

- Read `AGENTS.md` in the repository first; it wins over this file.
- Small classes, file-scoped namespaces, nullable reference types on.
- Name tests `Method_WhenCondition_ShouldResult`; one behavioural reason to fail per test.
- Never delete, skip (`Skip =`, `[Ignore]`) or loosen an existing test or assertion.
- Prefer a `[Theory]` with `[InlineData]` over copy-pasted `[Fact]`s.
- Run `dotnet test` before you finish; report the result in the run report.
