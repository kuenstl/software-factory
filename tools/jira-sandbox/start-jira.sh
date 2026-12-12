#!/usr/bin/env bash
# Starts a local Jira with the Atlassian Plugin SDK (its test licence allows 5 users) and, if
# Caddy is installed, an HTTPS proxy in front of it. See docs/jira-sandbox.md.
set -euo pipefail
cd "$(dirname "$0")"

command -v atlas-run-standalone >/dev/null || { echo "Install the Atlassian Plugin SDK first (docs/jira-sandbox.md)." >&2; exit 1; }
if command -v java >/dev/null; then
  major=$(java -version 2>&1 | sed -n '1s/.*"\([0-9]*\)[."].*/\1/p')
  [ "${major:-0}" -ge 17 ] || echo "warning: Java ${major:-?} found, Jira 9.x needs 11 or 17" >&2
fi

mkdir -p work
if command -v caddy >/dev/null; then
  caddy run --config Caddyfile --adapter caddyfile &
  proxy=$!
  trap 'kill "$proxy" 2>/dev/null || true' EXIT
else
  echo "caddy not found: Jira runs on http://localhost:2990/jira only, the factory needs https (docs/jira-sandbox.md)." >&2
fi

# Jira keeps its home, database and logs in work/amps-standalone; delete the folder to start over.
cd work
atlas-run-standalone --product jira --http-port 2990 --context-path /jira
