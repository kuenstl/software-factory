# Setting up the factory on a Windows Server

One factory for the team, as a Windows Service (REQ-018, ADR-0021, ADR-0037). People use it
in the browser and sign in with Windows; only the members of one AD group get in.

> Not yet tried on a Windows Server in a domain. The calls marked `UNVERIFIED` in
> `deploy/windows-server/install.ps1` and in [api-notes.md](api-notes.md) are the ones to
> watch on the first install; report what differs.

## What you need

| What | Notes |
| --- | --- |
| Windows Server 2022 or later, in the domain | DPAPI-NG needs Windows Server 2012 or later |
| A group managed service account, e.g. `CORP\svc-factory$` | installed on the server (`Install-ADServiceAccount`), with "Log on as a service" |
| An AD group, e.g. `CORP\Factory-Users` | its members may use the factory |
| A TLS certificate in `LocalMachine\My` | for the name people type, with its private key; note the thumbprint |
| .NET 10 SDK and Node 22 | only to publish from this repository; the service itself is self-contained |
| `git` on the `PATH` of the service account | the orchestrator needs it (arc42 §8) |

The service account runs the agents' code and the verification (RISK-001, RISK-004): give it
no rights it does not need, and no administrator rights.

## Install

In an elevated PowerShell, in a checkout of this repository:

```powershell
.\deploy\windows-server\install.ps1 `
  -ServiceAccount 'CORP\svc-factory$' `
  -AllowedGroup 'CORP\Factory-Users' `
  -CertificateThumbprint 'AB12CD34...'
```

The script

1. publishes the backend with the web UI into `%ProgramFiles%\SoftwareFactory`
   (`-PublishedDirectory` takes an already published folder instead);
2. creates `%ProgramData%\SoftwareFactory` for the database, secrets, keys and run data,
   readable by SYSTEM, the administrators and the service account only, and copies
   `factory/` into it;
3. writes `Hosting=Server`, `Secrets=Protected`, the folders and `Factory:Server` into
   `%ProgramFiles%\SoftwareFactory\appsettings.Production.json`, keeping other settings;
4. creates the `SoftwareFactory` service under the gMSA, restarting after a crash;
5. opens the port (`-Port`, default 443) in the firewall and starts the service.

Give the service account read access to the certificate's private key (certlm.msc, the
certificate, *All Tasks*, *Manage Private Keys*). Then open `https://<server>/`.

The service starts in demo mode, with the fake Jira and Bitbucket, so sign-in can be checked
first. Run the script again to update; the data and your settings stay.

## Real mode

Store the tokens as an administrator. The keys are protected with DPAPI-NG for the service
account and the administrators (`Factory:Server:KeyProtectionDescriptor`), so the service
can read what you store; nobody else can:

```powershell
$exe = "$env:ProgramFiles\SoftwareFactory\Factory.Web.exe"
$settings = '--Factory:Hosting=Server', "--Factory:DataDirectory=$env:ProgramData\SoftwareFactory",
  "--Factory:Server:KeyProtectionDescriptor=<the descriptor from appsettings.Production.json>"
'<jira token>' | & $exe secrets set jira-token @settings
```

The same for `bitbucket-token` (or `github-token`) and `copilot-token`. The installer sets
`Factory:GitHub:TokenSource` to `Store`: the service account has no GitHub CLI sign-in, so a
GitHub token must be stored (a fine-grained token with `Contents`, `Pull requests` and `Issues`;
REQ-039, ADR-0054). Then add `Mode`,
the system URLs and the repository to `appsettings.Production.json` as in
[desktop-and-server.md](desktop-and-server.md#starting-real-mode-req-031), with
`"Hosting": "Server"`, and restart the service (`Restart-Service SoftwareFactory`). A setup
that would half work stops the start and the reason is in the Application event log.

Running AI builds on TeamCity or GitHub Actions from the server is not set up here.

## Who did what

The audit page lists every outbound write with the Windows user who started it. Stopping or
restarting the service marks running runs as interrupted (REQ-004).

## Uninstall

```powershell
.\deploy\windows-server\uninstall.ps1
```

It removes the service, the firewall rule and the program folder, and keeps
`%ProgramData%\SoftwareFactory`. Delete that folder yourself to remove the data.
