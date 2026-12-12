# Architecture decision records

New decision: `node tools/docs/docs.mjs new adr "Title"` copies [template.md](template.md)
under a random ID such as `k7q2-title.md` (`ADR-k7q2`), so branches that run at the same time
never take the same one (ADR-4gnq). Never pick an ID by hand and never edit the decision of an
accepted ADR; supersede it. The numbers ADR-0001 to ADR-0085 were handed out before and stay.
`DocumentationTests` and `node tools/docs/docs.mjs check` fail on an ID used twice or on a new
number (a branch made with the old tool); `node tools/docs/docs.mjs renumber` gives such files
fresh IDs and rewrites their references in the files your branch changed.

The index is not committed (ADR-0071): `node tools/docs/docs.mjs generate` writes it to `docs/generated/adr-index.md`,
the old numbers first, then the random IDs by date. On GitHub, the file list of this folder serves as the index.
