# Architecture decision records

New decision: `node tools/docs/docs.mjs new adr "Title"` copies [template.md](template.md)
under the next free number (the highest on `origin/main` or in your tree, plus one). Never
edit the decision of an accepted ADR; supersede it. `DocumentationTests` and
`node tools/docs/docs.mjs check` fail when two files share a number: when main took your
number first, `node tools/docs/docs.mjs renumber` moves your new ADRs after main's and
rewrites their references in the files your branch changed (ADR-0071).

The index is not committed (ADR-0071): `node tools/docs/docs.mjs generate` writes it to `docs/generated/adr-index.md`.
On GitHub, the file list of this folder is the index: every ADR is named by its number.
