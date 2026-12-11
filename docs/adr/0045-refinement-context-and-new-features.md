# ADR-0045: Refinement context as snapshots, and new features that get their Jira issue on approval

- **Status:** Accepted; reading PDF and Word files added by ADR-0046; the start form of a new feature superseded by ADR-0058
- **Date:** 2026-12-10
- **Requirements:** REQ-037, REQ-002, QUAL-001, QUAL-004, QUAL-006

## Context

Developers want to give the refinement agent more than the ticket: notes, a design, a related Jira
issue, a GitHub issue. And an idea should be refinable before anyone has written a ticket for it.
The refinement is a pure state machine with one agent turn per step (ADR-0012); the agent has no
network and holds no token (QUAL-001), and every outbound write goes through `OutboundWriter`
(QUAL-006).

## Decision

- **Context is a snapshot stored with the refinement** (`Refinement.Context`, one JSON column):
  the orchestrator reads a Jira issue (`IIssueTracker.GetIssueAsync`) or a GitHub issue (a new
  read-only port, `IGitHubIssues`) with its own token when the user adds it, and keeps its text.
  A file is read in the browser and sent as text. The agent gets every item as its own
  `UntrustedData` block in each turn's prompt; per-step sessions (ADR-0012) need it each time.
- **Limits are plain and enforced in Core** (`RefinementContext`): 10 items, 100 000 characters a
  file (refused above) or an issue (cut, and marked), text only, no duplicates, not the ticket
  being refined.
- **Adding context while the agent asks re-asks the current step**, so the proposal can use it;
  the chat says which item was added. Starting over keeps the context.
- **The spec names the context** (kind and reference); file content never reaches Jira.
- **GitHub issues are read only when GitHub is already configured** as source control or build
  server, with the same token and HTTP client; otherwise `IGitHubIssues` is not registered and the
  service refuses with a reason. Demo mode has an in-memory GitHub with two issues.
- **A new feature is a refinement without a ticket** (`NewFeature`, `FeatureSummary`,
  `FeatureDescription`; `TicketKey` empty). The agent gets a ticket made of the summary and
  description with an empty key. Approval first creates the Jira issue through
  `OutboundWriter.CreateJiraIssueAsync` (new port method `IIssueTracker.CreateIssueAsync`, issue
  type `Factory:Jira:FeatureIssueType`, default `Story`), saves its key at once (so a retried
  approval does not create it twice), syncs it as a `Ticket`, renames the hidden scenarios after the
  key, and then writes sub-tasks and the spec comment as for any ticket. From then on it is an
  ordinary approved refinement of that ticket.

## Alternatives

- **Reading the issues again on every turn:** always fresh, but slower, and a context that changes
  under a conversation is surprising. A snapshot that can be removed and added again is simpler.
- **Letting the agent fetch issues itself:** would give the agent network and a token (QUAL-001).
- **Uploading binary documents (PDF, Word):** needs text extraction and more attack surface; text
  files cover notes and Markdown designs. Left for later.
- **Creating the Jira issue when the new feature is started:** simpler bookkeeping, but it puts
  half-thought ideas into Jira, which is what refining first is meant to avoid.
- **A placeholder `Ticket` row for a new feature:** it would show up in ticket lists and could be
  planned before it exists in Jira.

## Consequences

Each turn's prompt grows with the context (at most about 1 MB of text); the limits keep it bounded.
The issue snapshot can be stale; the user re-adds it. A new feature's spec is titled with its
summary, not a key, because the key exists only after approval. A GitHub token now also needs the
`Issues` (read) permission to read issues as context.
