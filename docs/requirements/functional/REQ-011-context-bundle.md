## REQ-011: Context bundle

- **Status:** Proposed
- **Milestone:** 3
- **Rationale:** An executor must get exactly the context it needs and nothing else.

### User story

As the orchestrator, I want to build one bundle per run, so that executors are isolated and failed nights can be replayed.

### Acceptance criteria

1. A bundle is a folder (and a zip of it) with `task.md`, `spec.md`, `prompt.md`, `impact-files.txt`, `run.json` (run id, run type, prompt version, allowed and denied tools, protected paths, test command, budgets) and `skills/`.
2. Hidden acceptance scenarios are never in the bundle.
3. Every bundle is stored so a failed night can be replayed.

### Out of scope

- Tokens in the bundle.

### Open questions

- None.
