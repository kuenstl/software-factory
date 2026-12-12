# ADR-jch7: Local Jira sandbox for connector checks

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-015, QUAL-010

## Context

The Jira client is verified against Atlassian's documentation and recorded responses only
(REQ-015, `api-notes/jira.md`). Several shapes are marked UNVERIFIED. A real Jira Data Center
needs a licence, and a customer's Jira is not for experiments. We want a server we can break.

## Decision

Provide `tools/jira-sandbox/`: a script that starts Jira with the Atlassian Plugin SDK (its
built-in test licence, 5 users), a Caddy file for the HTTPS the connector requires, and a Node
script that seeds an issue type, a custom field, a project and a token over REST. Setup is in
`docs/jira-sandbox.md`. The workflow and the required-field setting are changed by hand in the
admin UI: Jira has no REST resource for them. The tools are not part of the product and no test
or CI job runs them.

## Alternatives

- **Docker image with a timebomb licence.** Expires after 3 hours.
- **Switching off the HTTPS rule or the certificate check for the sandbox.** Weakens QUAL-010
  for a convenience. A local TLS proxy keeps the production code path.
- **Seeding by importing a Jira backup.** Ties the sandbox to one Jira version.

## Consequences

- Recorded responses can be replaced with real ones (REQ-015 gap), and the UNVERIFIED shapes
  checked, by hand.
- The scripts are unverified against a live SDK Jira until someone runs them; the seed script was
  only exercised against a mock server.
- The SDK's licence terms bind whoever runs it.
