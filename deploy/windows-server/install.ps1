#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
  Installs the Software Factory as a Windows Service on a team server (REQ-018, ADR-0021, ADR-0037).

.DESCRIPTION
  Publishes the backend with the web UI from this repository, creates the data folder under
  %ProgramData%\SoftwareFactory with access for the service account and administrators only,
  writes the server settings, creates the service under the group managed service account,
  opens the HTTPS port in the firewall and starts the service. Run it again to update: the data
  folder and settings you added are kept. The guide is docs/setup-windows-server.md.

.EXAMPLE
  .\install.ps1 -ServiceAccount 'CORP\svc-factory$' -AllowedGroup 'CORP\Factory-Users' -CertificateThumbprint 'AB12...'
#>
[CmdletBinding()]
param(
  # The group managed service account, with the trailing $.
  [Parameter(Mandatory)] [string] $ServiceAccount,
  # The AD group whose members may use the factory.
  [Parameter(Mandatory)] [string] $AllowedGroup,
  # The TLS certificate in LocalMachine\My.
  [Parameter(Mandatory)] [string] $CertificateThumbprint,
  [int] $Port = 443,
  [string] $InstallDirectory = (Join-Path $env:ProgramFiles 'SoftwareFactory'),
  [string] $DataDirectory = (Join-Path $env:ProgramData 'SoftwareFactory'),
  # An already published backend (dotnet publish with -p:BuildUi=true); empty publishes this repository.
  [string] $PublishedDirectory = ''
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SoftwareFactory'
$FirewallRule = 'Software Factory (HTTPS)'
$Repository = Resolve-Path (Join-Path $PSScriptRoot '..\..')

$thumbprint = ($CertificateThumbprint -replace '\s', '').ToUpperInvariant()
$certificate = Get-Item "Cert:\LocalMachine\My\$thumbprint" -ErrorAction SilentlyContinue
if (-not $certificate -or -not $certificate.HasPrivateKey) {
  throw "No certificate with a private key and the thumbprint $thumbprint is in LocalMachine\My."
}

# The account's SID names it in the ACLs and in the DPAPI-NG descriptor of the secret store's keys.
$sid = (New-Object System.Security.Principal.NTAccount($ServiceAccount)).Translate([System.Security.Principal.SecurityIdentifier]).Value

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing -and $existing.Status -ne 'Stopped') {
  Stop-Service -Name $ServiceName
}

# 1. The backend and the UI.
if ($PublishedDirectory) {
  New-Item -ItemType Directory -Force -Path $InstallDirectory | Out-Null
  Copy-Item -Path (Join-Path $PublishedDirectory '*') -Destination $InstallDirectory -Recurse -Force
} else {
  dotnet publish (Join-Path $Repository 'src\Factory.Web') -c Release -r win-x64 --self-contained -p:BuildUi=true -o $InstallDirectory
  if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
}

# 2. The data folder: SYSTEM, administrators and the service account only (S-1-5-18, S-1-5-32-544).
New-Item -ItemType Directory -Force -Path $DataDirectory | Out-Null
icacls $DataDirectory /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' "*${sid}:(OI)(CI)M" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "icacls failed on $DataDirectory." }
$config = Join-Path $DataDirectory 'factory'
if (-not (Test-Path $config)) {
  Copy-Item -Path (Join-Path $Repository 'factory') -Destination $config -Recurse
}

# 3. The server settings; other settings in an existing file are kept.
$settingsFile = Join-Path $InstallDirectory 'appsettings.Production.json'
$settings = if (Test-Path $settingsFile) { Get-Content $settingsFile -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
if (-not $settings.PSObject.Properties['Factory']) { $settings | Add-Member -NotePropertyName Factory -NotePropertyValue ([pscustomobject]@{}) }
$factory = $settings.Factory
$values = [ordered]@{
  Hosting = 'Server'
  Secrets = 'Protected'
  DataDirectory = $DataDirectory
  ConfigDirectory = $config
  Server = [pscustomobject][ordered]@{
    AllowedGroup = $AllowedGroup
    Port = $Port
    CertificateThumbprint = $thumbprint
    # UNVERIFIED: the "OR" syntax of DPAPI-NG protection descriptors (learn.microsoft.com was not reachable).
    KeyProtectionDescriptor = "SID=$sid OR SID=S-1-5-32-544"
  }
}
foreach ($name in $values.Keys) {
  $factory | Add-Member -NotePropertyName $name -NotePropertyValue $values[$name] -Force
}
# A service account has no GitHub CLI sign-in: the GitHub token comes from the store only (REQ-039, ADR-0056).
if (-not $factory.PSObject.Properties['GitHub']) { $factory | Add-Member -NotePropertyName GitHub -NotePropertyValue ([pscustomobject]@{}) }
$factory.GitHub | Add-Member -NotePropertyName TokenSource -NotePropertyValue 'Store' -Force
$settings | ConvertTo-Json -Depth 10 | Set-Content -Path $settingsFile -Encoding UTF8

# 4. The service under the gMSA, which has no password to give.
# UNVERIFIED: sc.exe config obj= without password= for a gMSA (learn.microsoft.com was not reachable).
$exe = Join-Path $InstallDirectory 'Factory.Web.exe'
if (-not $existing) {
  New-Service -Name $ServiceName -BinaryPathName "`"$exe`"" -DisplayName 'Software Factory' -StartupType Automatic `
    -Description 'Software Factory orchestrator (REQ-018)' | Out-Null
}
sc.exe config $ServiceName obj= $ServiceAccount | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sc.exe could not set $ServiceAccount as the service account." }
# Restart after a crash: after 1 minute, twice, then leave it stopped. UNVERIFIED: sc.exe failure syntax.
sc.exe failure $ServiceName reset= 86400 actions= restart/60000/restart/60000// | Out-Null

# 5. The firewall rule for HTTPS.
Get-NetFirewallRule -DisplayName $FirewallRule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $FirewallRule -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow | Out-Null

Start-Service -Name $ServiceName
Write-Host "Software Factory runs as $ServiceAccount on https://$($env:COMPUTERNAME):$Port/ (data in $DataDirectory)."
Write-Host "Store the tokens with: & '$exe' secrets set jira-token --Factory:Hosting=Server --Factory:DataDirectory='$DataDirectory' --Factory:Server:KeyProtectionDescriptor='SID=$sid OR SID=S-1-5-32-544'"
