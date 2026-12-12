# 9. Architecture decisions

Significant decisions are recorded as ADRs in [docs/adr/](../../adr/)
(ADR-0001). Their ID, title, status and date are in the files themselves; the
log below is generated from them (ADR-0061, ADR-0071). New ADRs get a random ID such as
ADR-k7q2 from `docs.mjs new`, so two branches never take the same one; ADR-0001 to ADR-0085
keep their numbers (ADR-4gnq).

## When to write an ADR

- A dependency or layering rule changes (§5).
- A framework, platform or major library is introduced, replaced or removed.
- A trust-boundary rule or an outbound write path changes (§3, QUAL-001, QUAL-006).
- A decision is expensive to reverse, or you were unsure and took the simpler option (AGENTS.md rule 9).

## Decision log

`node tools/docs/docs.mjs generate` writes the decision log, each ADR with its title, status and date, to
`docs/generated/decision-log.md` (ADR-0071). It is not committed, so two branches that add an
ADR never edit the same lines. The ADR files are in [docs/adr/](../../adr/).
