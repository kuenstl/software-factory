#!/usr/bin/env bash
# The Software Factory's AI run on a TeamCity agent (REQ-014 AC2, AC12).
#
# The orchestrator ships this script inside the bundle zip as .factory/agent/run.sh; the build step
# in .teamcity/settings.kts downloads the zip from the one-time link, extracts it to .factory/ in the
# checkout of the product repository and starts this script there.
#
# Needs on the agent: bash, git, coreutils `timeout`, the Copilot CLI as `copilot` on PATH, and the
# run type's test tools (e.g. dotnet). COPILOT_GITHUB_TOKEN comes from a TeamCity password parameter.
# The script never pushes. It always exits 0 so the artifacts are published; the orchestrator
# decides the run's status from them.
set -uo pipefail

out=factory-out
# No git hook, file system monitor or replacement object runs: an earlier run or the agent's
# code could have planted one. Diffs also take --no-ext-diff --no-textconv.
git() { command git -c core.hooksPath=/dev/null -c core.fsmonitor=false --no-replace-objects "$@"; }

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

# A clean tree at the base commit: nothing from an earlier run on this agent survives.
git checkout --quiet --force --detach "$base" 2>> "$out/agent-stderr.txt" \
  || fail "The base commit $base is not in this checkout (TeamCity's checkout may be shallow or of another repository)."
git reset --quiet --hard "$base"
git clean -ffdxq -e /.factory/ -e "/$out/"
rm -rf .git/hooks && mkdir -p .git/hooks .git/info
# The bundle, the agent's files and the artifacts never become part of the patch.
printf '\n/.factory/\n/%s/\n' "$out" >> .git/info/exclude
# The configuration git uses to collect the patch is this one, kept in this script's memory,
# whatever the agent's code writes to .git/config.
git_config=$(cat .git/config)

timeout "${minutes}m" copilot -p "$prompt" "${args[@]}" \
  > "$out/trajectory.jsonl" 2>> "$out/agent-stderr.txt"
agent=$?
# Only the script writes artifacts: anything else the agent left in the folder goes.
find "$out" -mindepth 1 ! -name trajectory.jsonl ! -name agent-stderr.txt -exec rm -rf {} +
echo "$agent" > "$out/agent-exit-code"

# From here on, code the agent wrote runs (the tests): it must not see the Copilot token.
unset COPILOT_GITHUB_TOKEN

[ -f .factory/run-report.md ] && cp .factory/run-report.md "$out/run-report.md"
[ -f .factory/out/usage.json ] && cp .factory/out/usage.json "$out/usage.json"

[ -d .git ] && [ ! -L .git ] || fail "The checkout's .git folder was replaced; no patch is collected."
rm -f .git/config && printf '%s\n' "$git_config" > .git/config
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
  timeout "${test_minutes}m" env -u COPILOT_GITHUB_TOKEN bash -c "$test_command" > "$out/test-output.txt" 2>&1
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
