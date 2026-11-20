## REQ-007: Risk-based review and review board

- **Status:** Proposed
- **Milestone:** 7
- **Rationale:** Reviewers must spend their attention where the risk is.

### User story

As a reviewer, I want factory pull requests split into hunks sorted by risk with agreed findings, so that I review the risky parts first.

### Acceptance criteria

1. The review engine fetches the diff from Bitbucket and splits it into hunks with the surrounding function or method.
2. Each hunk gets a tier from `factory/risk-zones.yaml` first, then from an AI classification (bug risk, missing tests, spec deviation); the zone always wins. Change size and test changes are additional signals.
3. A fresh-context reviewer session that never saw the implementation reviews each hunk with its context, the matching spec section and the acceptance criteria.
4. A second independent pass (different model or reordered prompt) runs; only findings both passes agree on are kept.
5. The review board lists open factory pull requests, hunks sorted by risk, and findings the user can accept or dismiss.
6. Posting is a separate explicit action: one Bitbucket comment per kept finding, anchored to the line, with severity and reason (optionally auto-post per tier).
7. Tiers are advisory; merge policy is enforced by Bitbucket merge checks. Never auto-merge.

### Out of scope

- Auto-merge.
- Enforcing merge policy in the framework.

### Open questions

- None.
