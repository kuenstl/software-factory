#!/usr/bin/env bash
# The Software Factory's AI run on a build agent (REQ-014 AC2, AC12, REQ-033).
#
# Shared by TeamCity (teamcity/.teamcity/settings.kts) and GitHub Actions (github-actions/factory-ai-run.yml).
# The orchestrator ships this script inside the bundle zip as .factory/agent/run.sh; the build step
# downloads the zip from the one-time link, extracts it to .factory/ in the
# checkout of the product repository and starts this script there.
#
# Needs on the agent: bash, git, coreutils `timeout`, the Copilot CLI as `copilot` on PATH, and the
# run type's test tools (e.g. dotnet). COPILOT_GITHUB_TOKEN comes from a TeamCity password parameter or a
# GitHub Actions repository secret.
# The script never pushes. It always exits 0 so the artifacts are published; the orchestrator
# decides the run's status from them.
set -uo pipefail

# The Copilot token leaves the environment before anything else runs: only the CLI gets it
# (ADR-0018). Git, the tests and anything an earlier run planted never see it.
copilot_token="${COPILOT_GITHUB_TOKEN-}"
unset COPILOT_GITHUB_TOKEN

out=factory-out
# No git hook, file system monitor or replacement object runs, and no global or system
# configuration is read: an earlier run or the agent's code could have planted one. Diffs also
# take --no-ext-diff --no-textconv.
git() {
  env -u GIT_CONFIG_PARAMETERS -u GIT_CONFIG_COUNT -u GIT_DIR -u GIT_WORK_TREE GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 GIT_TERMINAL_PROMPT=0 \
    git -c core.hooksPath=/dev/null -c core.fsmonitor=false --no-replace-objects "$@"
}

# The checkout's .git/ may come from an earlier build on this agent, whose tests could write
# anything into it (filters, attributes, includes). Only the settings that describe the
# repository are kept; everything that can run a command is dropped (ADR-0018).
reset_git_dir() {
  [ -d .git ] && [ ! -L .git ] || return 1
  rm -rf .git/hooks .git/info .git/config.worktree
  mkdir -p .git/hooks .git/info
  local kept=.git/config.factory
  rm -f "$kept"
  git config --file .git/config --get-regexp \
    '^(core\.(repositoryformatversion|bare|filemode|symlinks|ignorecase|precomposeunicode|logallrefupdates)|extensions\.(objectformat|partialclone|preciousobjects|refstorage)|remote\..+\.(url|fetch|promisor|partialclonefilter))$' \
    | while read -r key value; do git config --file "$kept" --add "$key" "$value"; done
  [ -f "$kept" ] || : > "$kept"
  mv -f "$kept" .git/config
}

# Everything the orchestrator decided is read now, before the agent can touch .factory/.
base=$(tr -d '[:space:]' < .factory/agent/base-commit)
minutes=$(tr -d '[:space:]' < .factory/agent/timeout-minutes)
test_minutes=$(tr -d '[:space:]' < .factory/agent/test-timeout-minutes)
test_command=$(cat .factory/agent/test-command)
prompt=$(cat .factory/agent/prompt.md)
mapfile -t args < .factory/agent/copilot-args

rm -rf "$out"
mkdir -p "$out" .factory/out
fail() { echo "$1" >> "$out/agent-stderr.txt"; exit 0; }

reset_git_dir || fail "The checkout has no .git folder; no patch can be collected."
# A clean tree at the base commit: nothing from an earlier run on this agent survives.
git checkout --quiet --force --detach "$base" 2>> "$out/agent-stderr.txt" \
  || fail "The base commit $base is not in this checkout (the build's checkout may be shallow or of another repository)."
git reset --quiet --hard "$base"
git clean -ffdxq -e /.factory/ -e "/$out/"
# A critic round starts from the run's change so far, applied and not committed (REQ-mj26 AC4): the patch
# collected below is against the base commit and so holds it too. Older bundles have no such file.
if [ -s .factory/agent/start.patch ]; then
  git apply --whitespace=nowarn .factory/agent/start.patch 2>> "$out/agent-stderr.txt" \
    || fail "The run's change so far does not apply to the base commit $base."
fi
# The bundle, the agent's files and the artifacts never become part of the patch.
printf '/.factory/\n/%s/\n' "$out" > .git/info/exclude
# The configuration git uses to collect the patch is this one, kept in this script's memory,
# whatever the agent's code writes to .git/config.
git_config=$(cat .git/config)

COPILOT_GITHUB_TOKEN="$copilot_token" timeout "${minutes}m" copilot -p "$prompt" "${args[@]}" \
  > "$out/trajectory.jsonl" 2>> "$out/agent-stderr.txt"
agent=$?
unset copilot_token
# Only the script writes artifacts: anything else the agent left in the folder goes.
find "$out" -mindepth 1 ! -name trajectory.jsonl ! -name agent-stderr.txt -exec rm -rf {} +
echo "$agent" > "$out/agent-exit-code"

# From here on, code the agent wrote runs (the tests); the token is already gone (see the top).

# Never through a symbolic link: the agent's code could point one at a file of this agent (ADR-0018).
copy_plain() { [ -f "$1" ] && [ ! -L "$1" ] && [ ! -L "$(dirname "$1")" ] && [ ! -L .factory ] && head -c 65536 "$1" > "$2"; }
copy_plain .factory/run-report.md "$out/run-report.md"
copy_plain .factory/out/usage.json "$out/usage.json"

[ -d .git ] && [ ! -L .git ] || fail "The checkout's .git folder was replaced; no patch is collected."
rm -rf .git/config .git/config.worktree .git/info/attributes && printf '%s\n' "$git_config" > .git/config
git add --all
git diff --cached --binary --no-ext-diff --no-textconv "$base" > "$out/patch.diff"

# The tests are the agent's code and can write anywhere this user can. Their hashes stay in this
# script's memory; a file that changed while the tests ran is removed (no patch: the run fails).
declare -A sealed
for f in patch.diff run-report.md usage.json; do
  [ -f "$out/$f" ] && sealed[$f]=$(sha256sum < "$out/$f")
done

# The tests run only when the agent finished on its own (REQ-014 AC8), with their own time limit.
if [ "$agent" -eq 0 ]; then
  timeout "${test_minutes}m" bash -c "$test_command" > "$out/test-output.txt" 2>&1
  echo $? > "$out/test-exit-code"
fi

for f in "${!sealed[@]}"; do
  if [ ! -f "$out/$f" ] || [ "$(sha256sum < "$out/$f")" != "${sealed[$f]}" ]; then
    rm -f "$out/$f"
    echo "$f changed while the tests ran; it was removed." >> "$out/agent-stderr.txt"
  fi
done
echo "$agent" > "$out/agent-exit-code"
find "$out" -mindepth 1 ! -name trajectory.jsonl ! -name agent-stderr.txt ! -name agent-exit-code \
  ! -name patch.diff ! -name run-report.md ! -name usage.json ! -name test-output.txt ! -name test-exit-code -exec rm -rf {} +

exit 0
