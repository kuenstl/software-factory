# 1. Introduction and goals

Software Factory is a small self-hosted orchestrator that runs AI coding
agents against a team's on-prem stack (Jira Data Center, Bitbucket Data
Center, TeamCity). It is the hands-on framework of the workshop "Die eigene
Software Factory"; the team keeps using it afterwards. Product truth is in
[PRODUCT.md](../../../PRODUCT.md), the brief in
[docs/IMPLEMENTATION.md](../../IMPLEMENTATION.md).

## Requirements overview

Four stages, each a requirement in [docs/requirements/](../../requirements/):
refine a ticket (REQ-002) → plan the night's runs (REQ-003, REQ-004) →
the latest runs (REQ-005, REQ-006) → risk-based review (REQ-007), with the factory's
metrics beside them (REQ-035). Demo mode
(REQ-001) runs all of it on a laptop.

## Quality goals

| Priority | Goal | Requirement |
| --- | --- | --- |
| 1 | Only the orchestrator holds Jira, Bitbucket and TeamCity tokens | QUAL-001, QUAL-005 |
| 2 | Hidden scenarios never reach an agent | QUAL-002 |
| 3 | Ticket, PR and repository text is untrusted data | QUAL-004 |
| 4 | Runs without customer systems | QUAL-003 |
| 5 | Every outbound write is audited, in one place | QUAL-006 |
| 6 | Reproducible runs | QUAL-007 |
| 7 | Readable for workshop participants | QUAL-009 |

## Stakeholders

| Who | Expects |
| --- | --- |
| C# developers of the customer team | A tool they can run, read and extend after two days |
| Workshop trainer | A demo that runs on a laptop and a projector |
| Customer IT / security | Tokens stay in one process; agents cannot push |
