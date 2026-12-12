# Copilot CLI (milestone 8, BuildAgentExecutor)

**`@github/copilot` 1.0.112** (npm; flags not yet re-verified on 1.0.125, which SDK 2.0.12 drives),
verified from `copilot --help`, `copilot help permissions` and
`copilot help environment`, run without a login:

| What | Verified |
| --- | --- |
| Headless run | `-p, --prompt <text>`: "Execute a prompt in non-interactive mode (exits after completion)" |
| Rules | `--allow-tool` / `--deny-tool` take `kind(argument)`: `shell(command:*?)` (dotnet, git, npm … match with their first subcommand: `shell(dotnet test)`, `shell(git push)`), `write(path?)`, `read(path?)` with globs, `url(domain-or-url?)`, `memory`, `<mcp-server>(tool?)`. "Deny rules win over every allow." Non-interactive mode denies what no rule allows. |
| Used flags | `--no-ask-user`, `--no-auto-update`, `--disable-builtin-mcps`, `--disallow-temp-dir`, `--secret-env-vars <vars>` (removed from shell and MCP environments), `--output-format json` (JSONL), `--usage-output-file <file>` (tokens per model), `--model <model>` |
| File access | "limited to the working directory and the system temp directory" (`--disallow-temp-dir` drops the temp directory) |
| Token | `COPILOT_GITHUB_TOKEN`, `GH_TOKEN`, `GITHUB_TOKEN` in that order of precedence |

The factory's tool patterns (`read`, `write`, `shell(<prefix>)`, `url`) are the
CLI's rule syntax, so they are passed as written (`CopilotCli.Arguments`);
`mcp` has no rule of its own: MCP servers are disabled instead.
**UNVERIFIED:** the JSON shape of the usage file (the help names input, output,
cache and reasoning tokens per model); `BuildAgentExecutor.UsageTokens` sums every
number whose name ends in `tokens`, except totals. Reading the prompt from stdin
is documented only with `--fleet` ("combine with -i, -p, or piped stdin"), so the
prompt stays a `-p` argument (at most 100 KiB, below Linux's 128 KiB per argument).
