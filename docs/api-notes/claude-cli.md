# Claude CLI and Copilot CLI detection (ADR-0059, ADR-0060)

Checked by hand with Claude Code 2.1.345 (`claude --help`, `claude auth status`), 2026-12-11:

| Used | What it does |
| --- | --- |
| `claude auth status` | Prints JSON with `loggedIn` (`true`/`false`), `authMethod`, `apiProvider`; the wizard reads `loggedIn` only. |
| `claude --version` | `2.1.345 (Claude Code)`. |
| `claude -p --input-format stream-json --output-format stream-json --verbose` | Headless streaming; `--verbose` is needed for stream-json output. |
| `--tools`, `--setting-sources`, `--strict-mcp-config`, `--disable-slash-commands`, `--no-session-persistence`, `--model`, `--effort` | In `claude --help`. |
| `--permission-mode manual`, `--permission-prompts host` | In `claude --help`: `manual` is a permission mode, `host` lets the SDK host or `--permission-prompt-tool` answer prompts. |
| `--permission-prompt-tool stdio`, `control_request`/`control_response` with `can_use_tool` | Tried with a signed-in Claude Code 2.1.346, 2026-12-11: the CLI sends `control_request` with `request.subtype` `can_use_tool`, `tool_name`, `input`; a `control_response` of `behavior` `deny` with a `message` reaches the model as a failed tool call and the session goes on. The flag is not listed in `claude --help`. |
| Order of tool use and question | Tried with a signed-in 2.1.346, 2026-12-12: the `assistant` message with the `tool_use` block (`ls -la \| head -5`) comes first, then the `control_request` `can_use_tool` with the same `tool_use_id`; after a `deny` the CLI sends a `user` message with a `tool_result` (`is_error` true, the deny message) for that id. A tool use is therefore judged only when its `tool_result` arrives without a question. |
| Read-only commands run without asking | Tried with 2.1.346: in `--permission-mode manual`, `cat a.txt` through Bash ran with no `control_request` (the CLI counts it as read-only), also with no user settings. |
| `--settings '{"permissions":{"ask":[...]}}'` | Tried with 2.1.346: an `ask` rule for each tool (`Bash`, `Read`, `Grep`, ...) makes the CLI send `can_use_tool` for `cat a.txt`, `Read` and `Grep` too. `ask` outranks `allow` rules, so allow rules in the user's settings no longer skip the factory. |
| `copilot --version` | UNVERIFIED output format; the first line is shown. The Copilot CLI has no documented sign-in check. |
