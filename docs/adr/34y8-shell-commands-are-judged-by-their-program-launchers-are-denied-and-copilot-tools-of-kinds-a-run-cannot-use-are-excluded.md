# ADR-34y8: Shell commands are judged by their program, launchers are denied and Copilot tools of kinds a run cannot use are excluded

- **Status:** Accepted
- **Date:** 2026-12-16
- **Requirements:** REQ-014, REQ-010, REQ-034, QUAL-001, QUAL-004

## Context

A security review of the tool policy (`ToolPolicy`, REQ-014 AC6) found that its hard rules looked
only at the first word of a command, split at spaces: `powershell -c iwr host`, `cmd /c curl host`,
`bash -c "curl host"`, `"curl" host`, `curl<TAB>host`, `python -c …` and `node -e …` all passed the
network check, and `git -c core.hooksPath=…` or `git config core.fsmonitor …` could plant a command
that git later runs in the orchestrator's source mirror. `shell(dotnet build)` did not match
`dotnet.exe build`, and on Windows the workspace check compared paths case-sensitively.

The planning agent (ADR-zw5m) runs in the orchestrator's own source mirror, on the machine that
holds the tracker and source-control tokens, and `planning-tools.yaml` accepted a bare `shell`
(every command).

The Copilot pre-tool hook makes no decision since REQ-014 AC20, so a tool reaches the policy only
through a permission request; that every built-in tool raises one is unverified
(docs/api-notes/copilot-sdk.md), and `AgentRequest.Kinds` was ignored by the Copilot runtime.

## Decision

- **A command is judged by its program.** It is split at any whitespace; the program loses quotes,
  carets, its folder and a Windows extension (`.exe`, `.cmd`, `.bat`, `.com`) and is compared
  without case and without a trailing version (`python3.12` is `python`). A program that is no
  plain name or path (`$SHELL`, `%COMSPEC%`, `A=b`, `(iwr`) is denied.
- **Launchers are always denied:** shells and programs that run a further command (`cmd`,
  `powershell`, `pwsh`, `bash`, `sh`, `wsl`, `env`, `xargs`, `sudo`, `start`, `Start-Process`,
  `Invoke-Expression` …). A team runs a script by its path (`./build.sh`) instead.
- **Script interpreters** (`python`, `node`, `perl`, `ruby`, `awk`, `sed`, `find` …) are denied
  unless an allowed `shell(<command>)` names them, and never with inline code (`-c`, `-e`,
  `--eval`, `-exec` and short option clusters that contain `c` or `e`).
- **git:** the subcommand is found after the global options; `git config`, `git maintenance`,
  `git credential` and every global option that changes git's configuration or where it looks
  (`-c`, `-C`, `--git-dir`, `--work-tree`, `--exec-path`, `--config-env`) are denied, as are the
  commands that reach a remote.
- **Allowed patterns** match the program regardless of case and of a Windows extension, and any
  whitespace between words; the folder must match. **Denied patterns** also match the program by
  its file name in any folder, so a deny is never weaker than an allow.
- **Windows paths** are compared to the workspace without case.
- **The planner may not run every command:** a bare `shell` in `planning-tools.yaml`'s
  `allowedTools` is a problem; only `shell(<command>)` (supersedes this part of ADR-zw5m).
- **Copilot:** the pre-tool hook denies a tool whose name is a known built-in tool of a kind the
  policy cannot allow at all (`AgentRequest.Kinds`), and always `web_fetch`; any other tool still
  falls through to the permission request. The session is created with those built-in tools and
  every MCP tool in `SessionToolOptions.ExcludedTools` (a `ToolSet`, SDK 2.0.12). The built-in
  tool names are unverified (docs/api-notes/copilot-sdk.md).

## Alternatives

- Parsing every shell's grammar (POSIX, cmd, PowerShell) to judge the inner command of `bash -c`:
  large, and each shell has its own quoting; denying the launcher is simpler and stricter.
- `AvailableTools` (an allowlist) in the Copilot session: the built-in tool names are unverified,
  so a wrong name would take a needed tool away and fail every run; an exclusion of a wrong name
  only leaves the hook and the permission request in charge.

## Consequences

- The policy is not a sandbox: an allowed `dotnet test` runs code the agent wrote, which can reach
  the network (RISK-001). The hard rules stop the obvious ways, not every way.
- A team whose build needs `bash build.sh` or `pwsh build.ps1` writes `./build.sh` or names an
  interpreter in a `shell(<command>)` pattern; shells stay denied.
- An agent that reads with `sed` or `awk` is refused and uses its read tools, as the run protocol
  already tells it (REQ-014 AC19).
