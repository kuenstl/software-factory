# Deploying on Windows Server

Production mode (ADR-0017) runs the orchestrator as a Windows service under a
group managed service account (gMSA). Users sign in with Windows authentication
and must be members of one AD group. Tokens live in a file encrypted with ASP.NET
Core Data Protection, whose keys DPAPI-NG binds to the gMSA. Everything is served
over HTTPS only.

## What you need

- Windows Server 2019 or later, joined to the domain, with the **.NET 10 runtime**
  (ASP.NET Core) installed.
- **git** on the PATH of the service account (the source mirror, verification,
  pushes).
- For the Copilot SDK executor and the agents: the **Copilot CLI** (see
  `docs/copilot-executor.md`) and the run types' tools, e.g. the .NET SDK.
- A **TLS certificate** for the factory's host name in the machine store.
- An **AD group** for the people who may use the factory, e.g. `EXAMPLE\Factory Users`.
- Tokens: a Jira PAT, a Bitbucket HTTP access token (repository write), a TeamCity
  access token (only for the TeamCity executor) and a Copilot token. Note each
  token's expiry date.

## 1. The service account

```powershell
# On a domain controller (or with the AD module), once per domain: a KDS root key must exist.
New-ADServiceAccount -Name gmsa-factory -DNSHostName factory.example.local `
  -PrincipalsAllowedToRetrieveManagedPassword "FACTORY-SRV$"

# On the factory server:
Install-ADServiceAccount gmsa-factory
Test-ADServiceAccount gmsa-factory        # True

# Kerberos for the web UI: the SPN of the host name the users open.
setspn -S HTTP/factory.example.local EXAMPLE\gmsa-factory$

# The SID, for the secrets rule below.
(Get-ADServiceAccount gmsa-factory).SID.Value
```

## 2. Install the files

1. `dotnet publish src/Factory.Web -c Release -o C:\SoftwareFactory\app`
2. Copy the team's `factory/` folder to `C:\SoftwareFactory\factory` (or clone the
   repository that holds it, so the configuration commit is recorded per run).
3. Create `C:\SoftwareFactory\data` and give `EXAMPLE\gmsa-factory$` **Full control**
   of it (Modify is not enough: the factory changes the folder's permissions). At
   start-up the factory removes inherited rights from the folder and keeps only the
   service account, the operators' group, SYSTEM and Administrators (QUAL-010): it
   holds the database, bundles, trajectories, workspaces, the mirror and the secrets.
   If it cannot, it logs a warning and starts anyway.

   ```powershell
   icacls C:\SoftwareFactory\data /grant "EXAMPLE\gmsa-factory$:(OI)(CI)F" "EXAMPLE\Factory Operators:(OI)(CI)F"
   ```

## 3. Configure `appsettings.Production.json`

```json
{
  "Factory": {
    "Mode": "Production",
    "DataDirectory": "C:\\SoftwareFactory\\data",
    "ConfigDirectory": "C:\\SoftwareFactory\\factory",
    "SourceRepository": "C:\\SoftwareFactory\\data\\mirror",
    "JiraProjectKey": "ACME",
    "BitbucketProjectKey": "ACME",
    "BitbucketRepositorySlug": "thermostat",
    "BaseBranch": "main",
    "ServiceAccountSid": "S-1-5-21-…-gmsa",
    "OperatorsGroupSid": "S-1-5-21-…-operators",
    "Authentication": { "AllowedGroup": "EXAMPLE\\Factory Users" },
    "Secrets": {
      "Provider": "ProtectedFile",
      "File": "C:\\SoftwareFactory\\data\\secrets.json",
      "KeysDirectory": "C:\\SoftwareFactory\\data\\secret-keys",
      "DpapiNgRule": "SID=S-1-5-21-…-gmsa OR SID=S-1-5-21-…-operators"
    },
    "Jira": { "BaseUrl": "https://jira.example.local" },
    "Bitbucket": { "BaseUrl": "https://bitbucket.example.local" },
    "TeamCity": { "BaseUrl": "https://teamcity.example.local" },
    "Executors": {
      "CopilotSdk": { "Enabled": true, "CliPath": "C:\\Tools\\copilot\\copilot.exe" },
      "TeamCity": { "Enabled": false, "OrchestratorUrl": "https://factory.example.local" }
    }
  },
  "Kestrel": {
    "Endpoints": {
      "Https": {
        "Url": "https://*:443",
        "Certificate": { "Subject": "factory.example.local", "Store": "My", "Location": "LocalMachine" }
      },
      "Probe": { "Url": "http://*:8080" }
    }
  }
}
```

The factory refuses to start, and says which setting is wrong, when the group is
missing, the Copilot SDK executor is off (refinement and review need it), the
secrets provider is `Environment`, the DPAPI-NG rule is missing, or a connector
URL is not `https://`. Tokens are never read from this file.

The `Probe` endpoint is plain HTTP for load balancers: only `/healthz` answers
there; every other request over HTTP gets 403. Leave it out if nothing probes the
factory, and open port 8080 only to the load balancer.

`AllowedGroup` takes `DOMAIN\Group` or the group's SID. `ServiceAccountSid` and
`OperatorsGroupSid` keep their access when an operator writes the secrets file
(step 4); without `ServiceAccountSid`, an operator could lock the service out.

## 4. Store the tokens

The DPAPI-NG rule decides who can read the secrets file. Name the gMSA and the
operators' group, so operators can update tokens without running as the gMSA:
`SID=<gMSA SID> OR SID=<operators group SID>`. Then, as an operator, from
`C:\SoftwareFactory\app`:

```powershell
$env:DOTNET_ENVIRONMENT = "Production"
.\Factory.Web.exe secrets set jira-token --expires 2027-05-31        # paste the token at the prompt
.\Factory.Web.exe secrets set bitbucket-token --expires 2027-05-31
.\Factory.Web.exe secrets set teamcity-token --expires 2027-05-31    # only for the TeamCity executor
.\Factory.Web.exe secrets set copilot-token --expires 2027-02-28
.\Factory.Web.exe secrets list            # names and expiry dates, never values
```

Each `set` asks for the value and does not show what you type or paste, so the
token is never on a command line and never in PowerShell's history file. Do not
pipe a literal token into the command (`"…" | …`): PowerShell would keep that line
in its history file. Piping from a file or another program works for automation.
The health page warns 14 days before an expiry date. To rotate a token, run
`secrets set` again; to remove one, `secrets remove <name>`.

If the operators' group is not in the rule, run the commands as the gMSA instead
(for example from a scheduled task that runs as `EXAMPLE\gmsa-factory$`).

For a real vault, implement `Factory.Web/Secrets/VaultSecretProvider.cs` and set
`"Provider": "Vault"`. Until then that provider reports every secret missing.

## 5. Install and start the service

```powershell
sc.exe create SoftwareFactory binPath= "C:\SoftwareFactory\app\Factory.Web.exe" `
  obj= "EXAMPLE\gmsa-factory$" start= delayed-auto
sc.exe description SoftwareFactory "Software Factory orchestrator"
New-NetFirewallRule -DisplayName "Software Factory HTTPS" -Direction Inbound -Protocol TCP -LocalPort 443 -Action Allow
# Only if a load balancer probes /healthz over HTTP:
New-NetFirewallRule -DisplayName "Software Factory probe" -Direction Inbound -Protocol TCP -LocalPort 8080 -RemoteAddress <load balancer> -Action Allow
Start-Service SoftwareFactory
```

At start-up the factory migrates its database and reports that it runs; then, in
the background, it clones or updates the source mirror from Bitbucket (the first
clone may take minutes) and syncs the tickets from Jira. When Jira or Bitbucket
cannot be reached it still runs; the health page shows the problem.

## 6. Check

1. Open `https://factory.example.local/` as a member of the group: you are signed
   in without a prompt (Kerberos). A user outside the group gets 403.
2. **Health & settings:** every connection OK (TeamCity says "not used" when its
   executor is off), every listed token stored with an expiry date, the
   configuration commit and the budgets as expected.
3. Refine one ticket and approve it; Jira gets the spec comment and the sub-tasks.
4. Plan one run with *Start now*; the morning report shows it and Bitbucket gets
   the pull request.
5. **Audit log:** the sync, the approval, the run, the push, the pull request and
   the comments, each with who did it.

## Operations

- **Logs:** the Windows Application event log when running as a service, and the
  console when run by hand. Tokens are never logged; connector errors are masked.
- **Backups:** `data\factory.db`, `data\secrets.json` and `data\secret-keys\`
  together (the secrets cannot be read without their keys, and the keys only by
  the accounts in the rule). Bundles and trajectories are evidence of past runs.
- **Updates:** stop the service, publish over `app\`, start the service; migrations
  run at start-up.
- **Risks to know:** the Copilot SDK executor and verification run the agent's code
  as the gMSA on this server (RISK-001, RISK-004). For untrusted work prefer the
  TeamCity executor with its own agent pool (`docs/teamcity.md`).
