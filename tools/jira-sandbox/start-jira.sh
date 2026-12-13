#!/usr/bin/env bash
# Starts a local Jira with the Atlassian Plugin SDK (its test licence allows 5 users) and, if
# Caddy is installed, an HTTPS proxy in front of it. See docs/jira-sandbox.md.
set -euo pipefail
cd "$(dirname "$0")"

command -v atlas-run-standalone >/dev/null || { echo "Install the Atlassian Plugin SDK first (docs/jira-sandbox.md)." >&2; exit 1; }
if command -v java >/dev/null; then
  major=$(java -version 2>&1 | sed -n '1s/.*"\([0-9]*\)[."].*/\1/p')
  case "${major:-}" in 11|17) ;; *) echo "warning: Java ${major:-?} found, Jira 9.x runs on 11 or 17 (set JAVA_HOME)" >&2 ;; esac
fi

mkdir -p work
if command -v caddy >/dev/null; then
  caddy run --config Caddyfile --adapter caddyfile &
  proxy=$!
  trap 'kill "$proxy" 2>/dev/null || true' EXIT
else
  echo "caddy not found: Jira runs on http://localhost:2990/jira only, the factory needs https (docs/jira-sandbox.md)." >&2
fi

# A pinned version: without one the SDK asks the Atlassian Marketplace for the latest Jira, and the
# connector notes (docs/api-notes/jira.md) are written against 9.12. JIRA_VERSION overrides it.
version="${JIRA_VERSION:-9.12.42}"
# Jira 9.12 on Java 17 needs these module flags; Jira's own start script sets them, the SDK's Tomcat
# does not. Taken from jira.user.jvmargs in the 9.12.42 POM. Without them Jira stops at start-up with
# "cannot access class sun.util.calendar.BaseCalendar$Date" and every URL answers 404.
jvmargs="-Xmx2g"
for module in java.base/java.lang java.base/java.lang.reflect java.base/java.util java.base/java.util.concurrent \
  java.base/java.util.concurrent.atomic java.base/java.io java.base/java.nio.file java.base/javax.crypto \
  java.management/javax.management java.desktop/sun.font java.base/sun.reflect.generics.parser java.base/java.time \
  java.base/java.math jdk.management/com.sun.management.internal; do
  jvmargs="$jvmargs --add-opens=$module=ALL-UNNAMED"
done
for module in java.base/sun.util.calendar java.base/sun.security.action java.xml/jdk.xml.internal; do
  jvmargs="$jvmargs --add-exports=$module=ALL-UNNAMED"
done

# Jira keeps its home, database and logs in work/amps-standalone-jira-<version>; delete work/ to start
# over. The SDK stops Jira when its input ends: run it in a terminal, not with input closed.
cd work
atlas-run-standalone --product jira --version "$version" --http-port 2990 --context-path /jira --jvmargs "$jvmargs"
