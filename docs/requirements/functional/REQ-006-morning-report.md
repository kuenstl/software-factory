## REQ-006: Morning report

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** The team must see in one place what happened overnight and what to improve.

### User story

As a team, I want one page per night summarising all runs, so that we can review results and improve prompts, skills and AGENTS.md.

### Acceptance criteria

1. One page per night lists runs, status, pull requests and failures with a cause category (context, prompt, spec, missing tests, infrastructure).
2. It shows scenario scores, patch guard rejections with their reason, and tokens per context source.
3. It shows the A/B comparison of runs that share a ticket and differ in prompt version.
4. It suggests improvements to `AGENTS.md`, skills or prompts taken from the run reports' open questions.
5. The report for a night lists, per run: ticket, run type, prompt version, executor, status, pull request, cause category, scenario score, patch guard findings, tests and tokens per source.
6. Runs of one experiment group are shown side by side with status, scenario score, tests, tokens and duration, and the better one is named (higher scenario score, then fewer tokens).
7. Open questions from run reports are listed as suggested improvements, each with its ticket and the file to improve (the spec for questions about behaviour, `AGENTS.md` or a skill for questions about the repository, the prompt otherwise).
8. The report defaults to the latest night with runs; other nights are reachable by date.

### Business rules

- Cause categories: blocked with open questions → spec; timed out or over budget → context; the executor or the factory failed → infrastructure; the test command failed, or a task of a task loop did not pass its review (REQ-017) → prompt; tests pass but hidden scenarios fail → missing tests.
- Suggested file: a question naming a file, build, test or command → AGENTS.md or a skill; a question about expected behaviour (should, expected, which, when) → the spec; otherwise the prompt.

### Out of scope

- Applying the suggested improvements automatically.

### Open questions

- None.
