# Claude CLI and Copilot CLI detection (ADR-0059, ADR-0060)

Checked by hand with Claude Code 2.1.345 (`claude --help`, `claude auth status`), 2026-12-11:

| Used | What it does |
| --- | --- |
| `claude auth status` | Prints JSON with `loggedIn` (`true`/`false`), `authMethod`, `apiProvider`; the wizard reads `loggedIn` only. |
| `claude --version` | `2.1.345 (Claude Code)`. |
| `claude -p --input-format stream-json --output-format stream-json --verbose` | Headless streaming; `--verbose` is needed for stream-json output. |
| `--tools`, `--setting-sources`, `--strict-mcp-config`, `--disable-slash-commands`, `--no-session-persistence`, `--model`, `--effort` | In `claude --help`. |
| `--permission-mode manual`, `--permission-prompts host` | In `claude --help`: `manual` is a permission mode, `host` lets the SDK host or `--permission-prompt-tool` answer prompts. |
| `--permission-prompt-tool stdio`, `control_request`/`control_response` with `can_use_tool` | UNVERIFIED: the flag is not in `claude --help` of this version; the protocol follows the Claude Code SDK's and is covered only by recorded lines. |
| `copilot --version` | UNVERIFIED output format; the first line is shown. The Copilot CLI has no documented sign-in check. |
