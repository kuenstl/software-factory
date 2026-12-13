# Local Bitbucket sandbox

A Bitbucket Data Center on your machine, without a customer licence, to run the Bitbucket connector
against a real server (REQ-015, ADR-92wy). Not part of the product: the scripts are in
`tools/bitbucket-sandbox/`. It works like the [Jira sandbox](jira-sandbox.md).

## Steps

The scripts look commands up only in the system directories (`/usr/local/sbin`, `/usr/local/bin`, `/usr/sbin`, `/usr/bin`, `/sbin`, `/bin`), never in one the user can write, and take Java from `JAVA_HOME`: install the tools there (apt packages are).

1. Install JDK 21, git and the [Atlassian Plugin SDK](https://developer.atlassian.com/server/framework/atlassian-sdk/install-the-atlassian-sdk-on-a-linux-or-mac-system/)
   (on Ubuntu the signed apt repository `https://packages.atlassian.com/debian/atlassian-sdk-deb/ stable contrib`).
   Bitbucket 10.5 needs Java 21: on 17 it stops at start-up with `UnsupportedClassVersionError …
   class file version 65.0`. Tried on 2026-12-13: SDK 8.2.8 (AMPS 8.1.2) with OpenJDK 21.0.13 runs
   Bitbucket 10.5.4. Set `JAVA_HOME` to the 21 JDK.
2. Install [Caddy](https://caddyserver.com/docs/install). The factory accepts only `https://` base
   URLs (QUAL-010), so Caddy puts TLS in front of Bitbucket.
3. `tools/bitbucket-sandbox/start-bitbucket.sh` starts both. Bitbucket listens on port 7990, Caddy on
   `https://localhost:7991`. Bitbucket's home, database and logs are in
   `tools/bitbucket-sandbox/work/amps-standalone-bitbucket-<version>`; delete `work/` to start over.
   The first start downloads Bitbucket (several minutes), and Bitbucket itself needs another two to
   three minutes until `http://localhost:7990/bitbucket/status` says `RUNNING`. The script pins
   Bitbucket 10.5.4 (`BITBUCKET_VERSION` overrides it) and the SDK's test data to the same version.
   The SDK stops Bitbucket when its input ends, so run the script in a terminal (in the background:
   `sleep infinity | start-bitbucket.sh`). The administrator is `admin`/`admin`.
4. Trust Caddy's local CA, or the connector refuses the certificate: `caddy trust` (system store),
   or `export SSL_CERT_FILE=<caddy data dir>/pki/authorities/local/root.crt` for the process that
   runs the factory. Never switch certificate checks off.
5. `node tools/bitbucket-sandbox/seed.mjs` creates project `SBX` and repository `thermostat`, pushes
   `samples/demo-repo` to `main` with a new repository access token (as a bearer header, as the
   factory pushes) and prints the settings and the token. `BITBUCKET_URL`, `BITBUCKET_USER`,
   `BITBUCKET_PASSWORD`, `BITBUCKET_PROJECT_KEY` and `BITBUCKET_REPO` override the defaults. Each run
   creates a new token; an existing repository is not pushed again.
6. Store the token: `dotnet run --project src/Factory.Web -- secrets set bitbucket-token <last valid day>`,
   set the values the script printed, then `setup check` and the health page's Bitbucket check.

## Recording the test responses

`node tools/bitbucket-sandbox/record.mjs` deletes and rebuilds repository `ACME/thermostat` from
`samples/demo-repo` (as committed) and records the responses the Bitbucket connector tests replay
(`tests/Factory.Tests/Connectors/Recorded/bitbucket`). It creates the sandbox user
`svc-software-factory` (password = name) with write access to project ACME and calls Bitbucket with
that user's HTTP access token, as the factory does. Pull requests 1 to 6 are made and deleted so that
the tests' 7, 8 and 9 come next, which needs a new repository. Commits have fixed names and times, so
commit ids stay the same; pull request times, comment ids and repository ids are Bitbucket's and can
change values the tests assert. The script also prints what it finds that it does not write, such
as the answer to a description of 32768 and 32769 characters. Then run the tests.

## When it does not start

- **The SDK asks the Atlassian Marketplace** for the latest version and fails where that host is
  not reachable: the script pins a version, keep it.
- **Maven Central answers 429** (rate limit, on shared IP addresses): Maven 3.5 in the SDK saves the
  error text as the artifact ("Checksum validation failed, expected Your …"). Delete the damaged
  files from `~/.m2/repository` (they contain "exceeded rate limits") and mirror Central in
  `~/.m2/settings.xml`, for example Google's mirror
  `https://maven-central.storage-download.googleapis.com/maven2` (`<mirrorOf>central</mirrorOf>`).
- **"Could not be connect to Bitbucket Server via JMX"**: Bitbucket itself did not start; see
  `work/amps-standalone-bitbucket-<version>/target/bitbucket-LATEST.log`.
