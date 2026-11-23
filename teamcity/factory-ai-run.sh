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
# No git hook runs: an earlier run could have planted one.
git() { command git -c core.hooksPath=/dev/null "$@"; }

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

git add --all
git diff --cached --binary "$base" > "$out/patch.diff"

# The tests run only when the agent finished on its own (REQ-014 AC8), with their own time limit.
if [ "$agent" -eq 0 ]; then
  timeout "${test_minutes}m" env -u COPILOT_GITHUB_TOKEN bash -c "$test_command" > "$out/test-output.txt" 2>&1
  echo $? > "$out/test-exit-code"
fi

exit 0
