#!/usr/bin/env bash
# The Software Factory's AI run on a TeamCity agent (REQ-014 AC2).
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
mkdir -p "$out" .factory/out
# The bundle, the agent's files and the artifacts never become part of the patch.
printf '\n/.factory/\n/%s/\n' "$out" >> .git/info/exclude

base=$(tr -d '[:space:]' < .factory/agent/base-commit)
if ! git checkout --quiet --detach "$base"; then
  echo "The base commit $base is not in this checkout." > "$out/agent-stderr.txt"
  exit 0
fi

mapfile -t args < .factory/agent/copilot-args
minutes=$(tr -d '[:space:]' < .factory/agent/timeout-minutes)

timeout "${minutes}m" copilot -p "$(cat .factory/agent/prompt.md)" "${args[@]}" \
  > "$out/trajectory.jsonl" 2> "$out/agent-stderr.txt"
agent=$?
echo "$agent" > "$out/agent-exit-code"

[ -f .factory/run-report.md ] && cp .factory/run-report.md "$out/run-report.md"
[ -f .factory/out/usage.json ] && cp .factory/out/usage.json "$out/usage.json"

git add --all
git diff --cached --binary "$base" > "$out/patch.diff"

# The tests run only when the agent finished on its own (REQ-014 AC8).
if [ "$agent" -eq 0 ]; then
  bash -c "$(cat .factory/agent/test-command)" > "$out/test-output.txt" 2>&1
  echo $? > "$out/test-exit-code"
fi

exit 0
