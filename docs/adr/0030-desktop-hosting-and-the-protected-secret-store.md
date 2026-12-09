# ADR-0030: Desktop hosting serves the UI itself, and tokens are kept with Data Protection

- **Status:** Accepted
- **Date:** 2026-12-08
- **Requirements:** REQ-017, QUAL-005

## Context

ADR-0020 decided the desktop backend: loopback on a free port, a token per start in a
file only the user can read, a loopback `Host` check, CORS for the Tauri origins only,
one backend per user, and a DPAPI-user secrets provider. Building phase 3 of
`docs/desktop-and-server.md` left three things open:

- how the UI in the webview gets the token,
- whether the webview loads the UI from the Tauri bundle (then it needs CORS for the
  Tauri origins, which could not be verified against the Tauri 2 docs from here) or
  from the backend,
- how a DPAPI-protected store can be tested off Windows and filled before the
  first-run wizard (REQ-017 AC5) exists.

## Decision

- `Factory:Hosting` is `Laptop` (default, as before: the configured URL, demo
  sign-in for this machine), `Desktop`, or `Server` (REQ-018, which stops the start
  for now). Hosting is orthogonal to `Factory:Mode`.
- **Desktop** (`Hosting/Desktop/`): the process first takes an exclusive lock on
  `backend.lock` in the state folder (`%LOCALAPPDATA%\SoftwareFactory`,
  `$XDG_STATE_HOME/software-factory`, or `Factory:StateDirectory`). A second backend
  stops with an error. The backend binds `http://127.0.0.1:0`, makes a 256-bit token,
  and once it listens writes `backend.json` (`url`, `token`, `processId`). On Linux
  and macOS the folder is 0700 and the file 0600. On Windows the ACL of
  `%LOCALAPPDATA%` applies. The file is deleted on stop. Host filtering allows only
  `localhost` and `127.0.0.1` and refuses an empty `Host`. A request is signed in,
  as the account the backend runs as, only with `Authorization: Bearer <token>` from
  a loopback address.
- **The webview loads the UI from the backend**, at `<url>/#token=<token>`. The UI
  keeps the token in session storage, removes it from the address, and sends it as
  a bearer header. The page and the API share one origin, so **there is no CORS**.
  This supersedes ADR-0020's "CORS allows only the Tauri origins". A fragment is
  never sent to the server or written to its logs.
- **`Factory:Secrets=Protected`** keeps each token as
  `<DataDirectory>/secrets/<name>.secret`, encrypted with ASP.NET Core Data
  Protection. The key ring is in `<DataDirectory>/keys`, and on Windows its keys are
  encrypted with DPAPI for the user (`ProtectKeysWithDpapi`). `Environment` (the
  `FACTORY_SECRET_*` variables) stays the default for development.
  `Factory.Web secrets set <name>` reads a value from standard input, and `remove`
  and `list` do what they say. The first-run wizard will use the same store.

## Alternatives

- Bundle the UI in the Tauri app and allow CORS for its origins: the origins differ
  per platform and could not be verified here (AGENTS.md rule 2). It also needs a
  configurable API base in the UI and widens what the backend accepts.
- `ProtectedData` (DPAPI directly): Windows only, so the store could not be tested
  on CI's Linux runners, and it needs a package. Data Protection is in the shared
  framework and gives DPAPI-NG for the server later (`ProtectKeysWithDpapiNG`,
  QUAL-005).
- A token in a cookie: a cross-site request would carry the cookie. A bearer header
  is sent only by code that has read the token.

## Consequences

- Phase 4 needs no Tauri CORS: the app reads `backend.json` and opens the URL with
  the token in the fragment.
- On Linux and macOS the key ring is not encrypted at rest. Only the folder modes
  protect it, and anyone who can read the data folder as the user can decrypt the
  tokens. That was already true of the database (RISK-001).
- The desktop backend is unreachable from other machines, so the TeamCityExecutor's
  bundle links do not work with it against a real TeamCity. Use the server hosting
  (REQ-018) for that.
