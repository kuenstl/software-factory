# Git isolation (ADR-0018)

Every git the factory starts runs with `GIT_CONFIG_GLOBAL=/dev/null` (`NUL` on Windows),
`GIT_CONFIG_NOSYSTEM=1`, `GIT_TERMINAL_PROMPT=0`, `-c core.hooksPath=/dev/null`,
`-c core.fsmonitor=false` and `--no-replace-objects`, and without inherited `GIT_CONFIG_*`,
`GIT_DIR`, `GIT_WORK_TREE` and similar variables (git-config(1) "ENVIRONMENT", git(1)).
`GIT_CONFIG_GLOBAL` and `GIT_CONFIG_NOSYSTEM` replace the global and system files; they need
git 2.32 (RISK-009). Pushes add `-c http.followRedirects=false`, `-c protocol.allow=never`,
`-c protocol.https.allow=always`, `-c protocol.file.allow=always` and the header as
`http.<remote>.extraHeader` (git-config(1) `http.<url>.*`, `protocol.<name>.allow`), and
`--no-verify` on commit and push.

Pass-to-pass verification (REQ-022, ADR-yg8h) applies only a patch's test files to the base commit with
`git apply --include=<pattern>`, once per path (git-apply(1) `--include`: only files whose path matches
are applied; the patterns are wildmatch patterns, so the factory escapes `*`, `?`, `[`, `]` and `\`
with a backslash). Tried locally with git 2.43 in `GitVerifierTests`.

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| git | 2.43 (installed): `GIT_CONFIG_COUNT`/`KEY_n`/`VALUE_n`, `--force-with-lease=<ref>:` with empty expectation | tried locally (above) |
