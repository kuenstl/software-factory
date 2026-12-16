# ADR-gs3c: Evidence bundle per run

- **Status:** Accepted
- **Date:** 2026-12-15
- **Requirements:** REQ-j3p3, REQ-011, REQ-009, QUAL-005, QUAL-010

## Context

What a run was given, what it produced, how the factory checked it and who acted on
it are stored in four places: the context bundle (REQ-011, the only part sealed with
a SHA-256), the run result in the database, the trajectory file and the audit log.
Someone who has to answer "why did the factory open this pull request, and was any
of it changed afterwards?" collects them by hand. `docs/IMPLEMENTATION.md` asks for
bundles to be stored for replay, not for a record of a run's output, so this is new
behaviour and needs a decision (requirements README).

## Decision

1. **One zip per run, written once when the run ends.** `NightRunner` writes it right
   after it stores the run's end and records `run.finish`, for every status. At that
   moment the branch, pull request and Jira comment of the run are already written
   and audited, so the bundle holds them. The risk-based review that starts after a
   successful run, and every decision a person makes on the board later, are not in
   it: the bundle is the record of the run, not of the pull request's life.
2. **Sealed with SHA-256, not signed.** `manifest.json` lists the SHA-256 of every
   other file; the zip's own SHA-256 is stored next to it (`.sha256`, as for context
   bundles), on the run (`Run.EvidenceSha256`) and in the audit log (`evidence.write`).
   A check compares all three levels. This detects a bundle changed on disk unless
   the run row and the audit log were changed too.
3. **The hash is not in the pull request description.** REQ-j3p3 AC8 asked for it, but
   the bundle includes the pull request, so it can only be written after the
   description is sent. Editing the description afterwards would be a second outbound
   write per run for no new information. AC8 is withdrawn; the audit log entry is
   the record outside the bundle.
4. **The secret leak check runs on every file** before the zip is stored
   (QUAL-005, ADR-0018). A bundle that would carry a guarded secret is not stored;
   the refusal is kept on the run (`Run.EvidenceRefusal`) and audited
   (`evidence.refused`). Writing the bundle never changes the run's status: a
   failure to write it is logged and kept as a refusal too.
5. **Stored beside the context bundles**, under `<work directory>/evidence/`
   (`run-<id>-evidence.zip` and `.sha256`), so demo mode keeps its own (ADR-0064),
   with the file permissions of the trajectories (QUAL-010).
6. **Audit entries in the bundle:** those whose target is `run <id>`, the run's ticket
   key (refinement, plan and Jira comments), `<repo> <branch>` of its branch (push,
   pull request) or `<repo> #<pull request>` (pull request comments, review request),
   up to the moment the bundle is written.

## Alternatives

- **Sign the bundle** with a key on the factory's machine or Sigstore. Stronger, but
  needs key management and rotation; the SHA-256 in three places is the simpler
  first step. A later ADR can add a signature next to the manifest.
- **Write the bundle before publishing** so its hash can go into the pull request
  description. Rejected: it would leave out the outbound writes, the part an auditor
  most wants to see.
- **Build the zip on each download** from the database. Rejected: nothing would show
  that the data had not changed since the run.

## Consequences

- Every run that ends from now on has a downloadable, checkable record; runs that
  ended before have none and say so on their page.
- A run's data is now stored twice (database and zip); the zips grow the data folder
  like the context bundles do. Nothing deletes either yet (REQ-j3p3 open question).
- Review decisions after the run are only in the audit log, not in any bundle.
