#!/usr/bin/env bash
# Starts a local Bitbucket Data Center with the Atlassian Plugin SDK (its test licence) and, if Caddy
# is installed, an HTTPS proxy in front of it. See docs/bitbucket-sandbox.md.
set -euo pipefail
cd "$(dirname "$0")"
# Commands are looked up only in fixed system directories, never in a directory the user can write:
# install the tools there (apt does), and Java through JAVA_HOME.
export PATH="/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
java="${JAVA_HOME:+$JAVA_HOME/bin/}java"

command -v atlas-run-standalone >/dev/null || { echo "Install the Atlassian Plugin SDK first (docs/bitbucket-sandbox.md)." >&2; exit 1; }
command -v git >/dev/null || { echo "Bitbucket needs git on the path." >&2; exit 1; }
if command -v "$java" >/dev/null; then
  major=$("$java" -version 2>&1 | sed -n '1s/.*"\([0-9]*\)[."].*/\1/p')
  case "${major:-}" in 21) ;; *) echo "warning: Java ${major:-?} found, Bitbucket 10.5 needs 21 (set JAVA_HOME)" >&2 ;; esac
fi

mkdir -p work
if command -v caddy >/dev/null; then
  caddy run --config Caddyfile --adapter caddyfile &
  proxy=$!
  trap 'kill "$proxy" 2>/dev/null || true' EXIT
else
  echo "caddy not found: Bitbucket runs on http://localhost:7990/bitbucket only, the factory needs https (docs/bitbucket-sandbox.md)." >&2
fi

# A pinned version: without one the SDK asks the Atlassian Marketplace for the latest Bitbucket, and
# the connector notes (docs/api-notes/bitbucket.md) are written against the 10.5 spec.
# BITBUCKET_VERSION overrides it, and the test data follows it: by default the SDK takes the newest
# (11.0 on 2026-12-13), made for another Bitbucket.
version="${BITBUCKET_VERSION:-10.5.4}"

# Bitbucket keeps its home, database and logs in work/amps-standalone-bitbucket-<version>; delete work/
# to start over. The SDK stops Bitbucket when its input ends: run it in a terminal, not with input closed.
cd work
atlas-run-standalone --product bitbucket --version "$version" --data-version "$version" --http-port 7990 --context-path /bitbucket --jvmargs "-Xmx2g"
