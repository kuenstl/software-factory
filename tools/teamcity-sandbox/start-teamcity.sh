#!/usr/bin/env bash
# Starts a local TeamCity server and one build agent, and, if Caddy is installed, an HTTPS proxy in
# front of the server. TeamCity Professional needs no licence key (100 build configurations, 3 agents).
# See docs/teamcity-sandbox.md.
set -euo pipefail
cd "$(dirname "$0")"
# Commands are looked up only in fixed system directories, never in a directory the user can write:
# install the tools there (apt does), and Java through JAVA_HOME.
export PATH="/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"
java="${JAVA_HOME:+$JAVA_HOME/bin/}java"

# The connector notes (docs/api-notes/teamcity.md) are written against the 2026.2 REST reference.
version="${TEAMCITY_VERSION:-2026.2.3}"
for tool in curl tar unzip python3; do
  command -v "$tool" >/dev/null || { echo "$tool is needed" >&2; exit 1; }
done
if command -v "$java" >/dev/null; then
  major=$("$java" -version 2>&1 | sed -n '1s/.*"\([0-9]*\)[."].*/\1/p')
  case "${major:-}" in 17|21) ;; *) echo "warning: Java ${major:-?} found, TeamCity $version runs on 17 or 21 (set JAVA_HOME)" >&2 ;; esac
fi

mkdir -p work
server="work/TeamCity-$version"
if [[ ! -x "$server/bin/teamcity-server.sh" ]]; then
  mkdir -p "$server.part"
  # The distribution JetBrains publishes for Linux and macOS.
  if ! curl --proto =https --proto-redir =https --tlsv1.2 -fsSL "https://download.jetbrains.com/teamcity/TeamCity-$version.tar.gz" | tar -xz -C "$server.part" --strip-components=1; then
    # Where download.jetbrains.com is not reachable: the same server from the official Docker image
    # jetbrains/teamcity-server, read from Docker Hub's registry API without Docker. The layer that
    # holds /opt/teamcity is the largest one; its sha256 is checked against the image manifest.
    echo "download.jetbrains.com failed, taking TeamCity from the Docker image jetbrains/teamcity-server:$version" >&2
    rm -rf "$server.part" && mkdir -p "$server.part"
    image=jetbrains/teamcity-server
    token=$(curl --proto =https --tlsv1.2 -fsS "https://auth.docker.io/token?service=registry.docker.io&scope=repository:$image:pull" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')
    manifest() { curl --proto =https --tlsv1.2 -fsS -H "Authorization: Bearer $token" -H "Accept: application/vnd.oci.image.index.v1+json, application/vnd.docker.distribution.manifest.list.v2+json, application/vnd.oci.image.manifest.v1+json" "https://registry-1.docker.io/v2/$image/manifests/$1"; }
    linux=$(manifest "$version" | python3 -c 'import json,sys; print(next(m["digest"] for m in json.load(sys.stdin)["manifests"] if m["platform"]["os"] == "linux" and m["platform"]["architecture"] == "amd64"))')
    layer=$(manifest "$linux" | python3 -c 'import json,sys; print(max(json.load(sys.stdin)["layers"], key=lambda l: l["size"])["digest"])')
    curl --proto =https --proto-redir =https --tlsv1.2 -fsSL -o work/layer.tgz -H "Authorization: Bearer $token" "https://registry-1.docker.io/v2/$image/blobs/$layer"
    echo "${layer#sha256:}  work/layer.tgz" | sha256sum -c --quiet
    tar -xzf work/layer.tgz -C "$server.part" --strip-components=2 opt/teamcity
    rm work/layer.tgz
  fi
  mv "$server.part" "$server"
fi

if command -v caddy >/dev/null; then
  caddy run --config Caddyfile --adapter caddyfile &
  proxy=$!
else
  echo "caddy not found: TeamCity runs on http://localhost:8111 only, the factory needs https (docs/teamcity-sandbox.md)." >&2
fi

# The data directory (configuration, build history, the internal HSQLDB database) is work/data;
# delete work/ to start over.
export TEAMCITY_DATA_PATH="$PWD/work/data" TEAMCITY_SERVER_MEM_OPTS="${TEAMCITY_SERVER_MEM_OPTS:--Xmx2g}"
"$server/bin/teamcity-server.sh" run > work/server.log 2>&1 &
tc=$!
trap 'kill "$tc" ${proxy:-} 2>/dev/null || true; [[ -x work/agent/bin/agent.sh ]] && work/agent/bin/agent.sh stop force >/dev/null 2>&1 || true' EXIT
echo "TeamCity $version starts on http://localhost:8111 (log: work/server.log)."
echo "The first start asks in the browser to confirm the data directory, choose the database and accept the licence agreement (docs/teamcity-sandbox.md)."

# The agent comes from the server once it is set up. It runs builds in work/agent/work.
until curl -fsS -o /dev/null http://localhost:8111/update/buildAgent.zip 2>/dev/null; do
  kill -0 "$tc" 2>/dev/null || { echo "TeamCity stopped, see work/server.log" >&2; exit 1; }
  sleep 10
done
if [[ ! -x work/agent/bin/agent.sh ]]; then
  curl -fsSL -o work/buildAgent.zip http://localhost:8111/update/buildAgent.zip
  unzip -q -o work/buildAgent.zip -d work/agent && rm work/buildAgent.zip
  chmod +x work/agent/bin/*.sh
  sed -e 's#^serverUrl=.*#serverUrl=http://localhost:8111#' -e 's#^name=.*#name=sandbox-agent#' \
    work/agent/conf/buildAgent.dist.properties > work/agent/conf/buildAgent.properties
fi
work/agent/bin/agent.sh start
echo "Agent sandbox-agent started (log: work/agent/logs/teamcity-agent.log); record.mjs authorizes it."
wait "$tc"
