#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
  Removes the Software Factory service and its firewall rule (REQ-018 AC8, ADR-0037).

.DESCRIPTION
  Stops and deletes the service, removes the firewall rule and the program folder, and keeps the
  data folder (database, secrets, keys, run results). Delete that folder yourself to remove all data.
#>
[CmdletBinding()]
param(
  [string] $InstallDirectory = (Join-Path $env:ProgramFiles 'SoftwareFactory'),
  # Shown only, never deleted.
  [string] $DataDirectory = (Join-Path $env:ProgramData 'SoftwareFactory')
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'SoftwareFactory'
$FirewallRule = 'Software Factory (HTTPS)'

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
  if ($service.Status -ne 'Stopped') {
    # Running runs are marked interrupted on the way down (REQ-004, REQ-018 AC7).
    Stop-Service -Name $ServiceName
  }
  # Remove-Service needs PowerShell 6; sc.exe works in Windows PowerShell 5.1 too.
  sc.exe delete $ServiceName | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "sc.exe could not delete the service $ServiceName." }
}

Get-NetFirewallRule -DisplayName $FirewallRule -ErrorAction SilentlyContinue | Remove-NetFirewallRule

if (Test-Path $InstallDirectory) {
  Remove-Item -Path $InstallDirectory -Recurse -Force
}

Write-Host "Software Factory is removed. The data folder $DataDirectory is kept."
