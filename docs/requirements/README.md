# Requirements

What the Software Factory must do (`REQ-###`) and how well (`QUAL-###`).
Code implements only behaviour backed by a requirement here and by tests.
The source of every requirement is [docs/IMPLEMENTATION.md](../IMPLEMENTATION.md);
a requirement may not add behaviour that is not in it without a recorded decision.

| Document | Purpose |
| --- | --- |
| [functional-requirements.md](functional-requirements.md) | Index of `REQ-###`, one file each under `functional/` |
| [quality-requirements.md](quality-requirements.md) | `QUAL-###` (security, determinism, traceability, …) |
| [traceability.md](traceability.md) | Requirement → Gherkin feature → tests → code |
| [glossary.md](glossary.md) | Terms |

## Rules

- Identifiers are stable and never reused or renumbered. A requirement that no
  longer applies becomes `Obsolete` or `Superseded by REQ-###`.
- Lifecycle: `Proposed → Accepted → Implemented`. `Implemented` means its
  acceptance scenarios pass.
- A requirement's status is written in its file, its index row and its
  traceability row; `DocumentationTests` fails the build when they differ.
- Gherkin features under `tests/Factory.Tests/Acceptance/Features/` carry the
  tag `@REQ-###` of the requirement they verify.
- Open questions are written into the requirement, never guessed away.
- Coverage of `src/` may not fall below the thresholds of QUAL-011; check with
  `dotnet test SoftwareFactory.sln -p:CollectCoverage=true`.

New requirement: copy [templates/requirement-template.md](../../templates/requirement-template.md).
