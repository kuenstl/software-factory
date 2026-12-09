# 2. Architecture constraints

| Constraint | Background |
| --- | --- |
| .NET 10 LTS, centrally pinned packages; a SvelteKit UI over a JSON API | ADR-0006, ADR-0019, ADR-0028 |
| Runs on the customer's Windows VM; workshop participants use Windows | ADR-0005, ADR-0010 |
| Jira DC, Bitbucket DC and TeamCity on-prem; reached only over their REST APIs and git | ADR-0007 |
| No API is used that is not verified against its package or official docs (`docs/api-notes.md`) | AGENTS.md rule 2 |
| Every external system has a port in Core and an in-memory fake | AGENTS.md rule 3, ADR-0003 |
| Only the orchestrator holds Jira, Bitbucket and TeamCity tokens; executors never push | AGENTS.md rule 4, QUAL-001 |
| Untrusted input enters prompts only as delimited data; agents get no network or push tools | AGENTS.md rule 5, QUAL-004 |
| Every behaviour change names a requirement and has a Gherkin scenario | AGENTS.md rule 1, QUAL-008 |
| Coverage of `src/` does not fall below the gate | QUAL-011, ADR-0024 |
| MIT-licensed; bundled third-party assets keep their licenses and are listed in `THIRD-PARTY-NOTICES.md`; a copyleft runtime dependency needs an ADR | ADR-0034, QUAL-012 |
