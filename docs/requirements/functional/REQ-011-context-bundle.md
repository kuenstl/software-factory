## REQ-011: Context bundle

- **Status:** Implemented
- **Milestone:** 3
- **Rationale:** An executor must get exactly the context it needs and nothing else.
- **Gherkin:** `Acceptance/Features/ContextBundle.feature`
- **Tests:** `Bundles/BundleStoreTests`, `Bundles/BundleValidatorTests`
- **Implementation:** `Factory.Core/Bundles/*`

### User story

As the orchestrator, I want to build one bundle per run, so that executors are isolated and failed nights can be replayed.

### Acceptance criteria

1. A bundle is a folder (and a zip of it) with `task.md`, `spec.md`, `plan.md` (the approved plan, REQ-034 AC9; empty for a run without one), `prompt.md`, `impact-files.txt`, `run.json` (run id, run type, prompt version, allowed and denied tools, protected paths, test command, budgets), `skills/` and `features/` (the visible feature files of the approved refinement, REQ-038).
2. Hidden acceptance scenarios are never in the bundle.
3. Every bundle is stored so a failed night can be replayed.
4. `task.md` holds the ticket key, summary, description and acceptance criteria; everything taken from the ticket is delimited as untrusted data. `run.json` also records the ticket key and the commit of `factory/`. `skills/` holds the run type's skill files.
5. After it is built, the bundle is validated: every file is present, `run.json` matches the run it was built for, there is no `.feature` file outside `features/`, and no file contains the text of one of the ticket's hidden scenarios. A bundle that fails validation is not stored.
6. A stored bundle can be loaded again for replay. Its zip is checked against the SHA-256 recorded when it was built, and the loaded bundle equals the one built.

### Business rules

- The bundle builder never receives the refinement, only the approved spec, the visible feature files, the approved plan and the impact files (the files of the plan's tasks, ADR-0048), so hidden scenarios cannot reach it by construction; validation checks it again.
- Bundles are stored under `<DataDirectory>/bundles/run-<id>/` with `run-<id>.zip` and `run-<id>.zip.sha256`. A run's bundle is built once; building it again is refused.

### Out of scope

- Tokens in the bundle.
- Starting an executor on a replayed bundle (the scheduler, milestone 6).

### Open questions

- None.
