## Summary

Read the factory's recent runs (canned demo result) and propose two changes to factory/; nothing was changed.

## Open questions

- factory/prompts/implement-ticket/v2.md: keep v2 as the default and retire v1; v1 runs fail their hidden scenarios more often than v2 runs on the same tickets (because the A/B runs of the demo night score v1 lower).
- factory/skills/csharp-conventions.md: add "a value that can be undefined (NaN, an empty list) is checked before it is used"; the tech-debt scan and the bug ACME-107 both found a division by zero days that returned NaN.

## Steps taken

- Read the run history in prompt.md
- Grouped the runs by run type, prompt version and failure category
- Wrote the proposals into the run report; changed no file
