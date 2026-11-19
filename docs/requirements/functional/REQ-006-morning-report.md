## REQ-006: Morning report

- **Status:** Proposed
- **Milestone:** 6
- **Rationale:** The team must see in one place what happened overnight and what to improve.

### User story

As a team, I want one page per night summarising all runs, so that we can review results and improve prompts, skills and AGENTS.md.

### Acceptance criteria

1. One page per night lists runs, status, pull requests and failures with a cause category (context, prompt, spec, missing tests, infrastructure).
2. It shows scenario scores, patch guard rejections with their reason, and tokens per context source.
3. It shows the A/B comparison of runs that share a ticket and differ in prompt version.
4. It suggests improvements to `AGENTS.md`, skills or prompts taken from the run reports' open questions.

### Out of scope

- Applying the suggested improvements automatically.

### Open questions

- None.
