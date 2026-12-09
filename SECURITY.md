# Security policy

The Software Factory runs AI agents against source code and holds tokens for Jira,
Bitbucket and TeamCity, so security reports are welcome and taken seriously.

## Reporting a vulnerability

Please **do not open a public issue**. Report it privately through GitHub's
[private vulnerability reporting](https://github.com/kuenstl/software-factory/security/advisories/new)
for this repository. If that form is not available, contact the maintainer
privately through their [GitHub profile](https://github.com/kuenstl) and ask for a
private channel; do not put details in the first message. Include the affected version or commit, the steps to reproduce
and the impact you see.

You will get an answer within a few working days. Fixes are released on `main`;
there are no maintained release branches yet.

## In scope

In particular the trust boundaries the design relies on (see `docs/requirements/quality-requirements.md`):

- an executor or agent getting hold of a token, network access or a push path (QUAL-001, QUAL-004);
- ticket text, PR comments or repository content escaping its delimiters in a prompt (QUAL-004);
- an outbound write that bypasses the audited write path (QUAL-006);
- secrets that end up in logs, bundles or the UI (QUAL-005);
- unauthenticated access to the API, run reports or trajectories (QUAL-010).

Demo mode signs in a fixed dev user on purpose and is not meant to be exposed on a network.
