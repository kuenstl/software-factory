# ADR-0057: The first-run wizard asks for repository addresses and uses the local agents' logins

- **Status:** Accepted
- **Date:** 2026-12-11
- **Requirements:** REQ-017 (AC5.2, AC5.3), REQ-031 (AC6), REQ-039, QUAL-001

## Context

The wizard of ADR-0054 had five steps and asked in the vocabulary of the APIs: the GitHub API URL
three times, the repository's owner and name apart, the address for git, a TeamCity address even for
GitHub Actions, and a token or key for every agent. A developer already has the repository's address
in the browser, and has the Copilot CLI and the Claude CLI signed in. Asking for more was long and
easy to get wrong (`https://github.com/o/r` is not the API address).

## Decision

- **One repository address.** `setup save` accepts `repositoryUrl` (and `issueRepositoryUrl` for the
  issues of another GitHub repository). `RepositoryUrl` (Factory.Web) reads what a browser or
  `git clone` shows: `https://github.com/o/r[.git]`, `git@host:o/r.git`, Bitbucket Data Center
  `https://HOST[/ctx]/scm/PROJECT/r.git` and `…/projects/PROJECT/repos/r/…`. `github.com` gets
  `https://api.github.com`; any other host with `owner/repo` is a GitHub Enterprise Server
  (`https://HOST/api/v3`, git at `https://HOST`). Bitbucket Cloud, `http://`, credentials in the
  address and anything without owner and repository are refused with the reason.
  `SetupCommand.Expand` turns it into the existing settings keys; a field given explicitly wins, so
  `settings.json` and the old fields stay valid. The parsing lives only in the backend: the wizard
  page does not repeat it.
- **Defaults from the system.** GitHub implies GitHub Issues (of the same repository) and GitHub
  Actions; Bitbucket implies Jira and TeamCity, whose addresses and the Jira project key the
  wizard then asks for. Choosing Jira or TeamCity with GitHub stays possible behind "Use other systems".
- **The agents' own logins.** `setup check` reports the Copilot CLI and the Claude CLI found on
  the PATH (`AgentDetection`: `--version`, and `claude auth status` for the login). Copilot: the
  wizard saves the CLI's path as `Factory:Executors:CopilotSdk:CliPath`; the SDK shipped with the app
  already drives that CLI and, without a stored token, its signed-in user. Claude: ADR-0058. The
  `copilot-token` stays optional and is shown only when stored. A chosen CLI that is missing, or a Claude CLI
  that is not signed in, is listed as missing in the check.
- **Three steps:** repository, agent (with the Jira and TeamCity addresses when they are needed),
  tokens and start. Git is checked silently.

## Consequences

- One pasted address replaces about ten fields for GitHub; Bitbucket still needs Jira and TeamCity.
- The Copilot CLI has no documented sign-in check, so the wizard can only say "found" for it
  (UNVERIFIED, docs/api-notes.md); a run without a login fails with the CLI's own message.
- `setup check` now starts two programs of the user's (`--version`, `claude auth status`), with fixed
  arguments and a timeout; it still creates no file.
