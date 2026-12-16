#Requires -Version 7
<#
.SYNOPSIS
  Installs the Windows installer silently, runs what it installed, installs it again over the
  running app and uninstalls it (REQ-017 AC1, AC3).

.DESCRIPTION
  The CI job `desktop` runs this on Windows after `npx tauri build`, so the installer is not only
  built but tried:
  1. The installer asks for no admin rights (its manifest runs it as the invoking user), installs
     under %LOCALAPPDATA% and registers itself for the current user only (HKCU, not HKLM).
  2. The installed folder holds the app, the backend sidecar and the backend's resources.
  3. The installed backend, started with the arguments the app gives it (Layout::arguments in
     src-tauri/src/backend.rs) and without .NET or Node on the PATH, writes backend.json, answers
     /healthz, refuses /api without the token, answers it with the token, and stops on
     POST /api/backend/stop.
  4. The installed app starts, its first-run wizard finishes with "Demo" and its window then shows
     the UI (window-check.ps1, through UI Automation).
  5. The same installer, run again while the app and its backend run, closes both, replaces the
     files (a file the backend no longer ships does not stay behind, nor does backend.old), and
     the app starts again with its backend.
  6. The uninstaller, with /DELETEAPPDATA, removes the folder, the registration and the factory's
     own folder under %LOCALAPPDATA%.

.EXAMPLE
  pwsh desktop/scripts/smoke-windows.ps1 -Installer 'desktop/src-tauri/target/release/bundle/nsis/Software Factory_0.1.0_x64-setup.exe'
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string] $Installer,
  [string] $ProductName = 'Software Factory',
  [int] $TimeoutSeconds = 90
)

$ErrorActionPreference = 'Stop'
$UninstallKey = "Software\Microsoft\Windows\CurrentVersion\Uninstall\$ProductName"

function Wait-Until([scriptblock] $Condition, [string] $What) {
  $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
  while ((Get-Date) -lt $deadline) {
    if (& $Condition) { return }
    Start-Sleep -Milliseconds 500
  }
  throw "Timed out after $TimeoutSeconds s waiting for: $What"
}

# Runs an installer or uninstaller and waits for its own process only, at most $TimeoutSeconds.
# Not `Start-Process -Wait`: PowerShell 7 then also waits for every process it started, such as
# an app or a backend that keeps running, and the job hangs until its timeout without a log.
function Invoke-Setup([string] $FilePath, [string[]] $Arguments, [string] $What) {
  $process = Start-Process -FilePath $FilePath -ArgumentList $Arguments -PassThru
  $null = $process.Handle # without it ExitCode stays empty once the process has ended
  if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    throw "Timed out after $TimeoutSeconds s waiting for $What to finish."
  }
  $process.ExitCode
}

function Step([string] $Text) { Write-Host "::group::$Text" }
function Done { Write-Host '::endgroup::' }

$Installer = (Resolve-Path $Installer).Path
if (Test-Path "HKCU:\$UninstallKey") { throw "$ProductName is installed already; the smoke test needs a clean machine." }

Step '1. The installer asks for no admin rights'
# The manifest NSIS embeds for `RequestExecutionLevel user` (Tauri's installMode currentUser).
$bytes = [System.IO.File]::ReadAllBytes($Installer)
$text = [System.Text.Encoding]::UTF8.GetString($bytes)
if ($text -notmatch 'requestedExecutionLevel\s+level="asInvoker"') {
  throw 'The installer manifest does not run it as the invoking user (requestedExecutionLevel asInvoker).'
}
$exitCode = Invoke-Setup $Installer @('/S') 'the installer'
if ($exitCode -ne 0) { throw "The installer exited with $exitCode." }
if (-not (Test-Path "HKCU:\$UninstallKey")) { throw "The installer registered nothing under HKCU:\$UninstallKey." }
if (Test-Path "HKLM:\$UninstallKey") { throw "The installer registered itself for all users (HKLM:\$UninstallKey)." }
$registration = Get-ItemProperty "HKCU:\$UninstallKey"
$install = $registration.InstallLocation.Trim('"')
if (-not $install.StartsWith($env:LOCALAPPDATA, [System.StringComparison]::OrdinalIgnoreCase)) {
  throw "Installed in $install, not under %LOCALAPPDATA% ($env:LOCALAPPDATA)."
}
Write-Host "Installed in $install"
Done

Step '2. The installed files'
$app = Join-Path $install $registration.MainBinaryName
$sidecar = Join-Path $install 'factory-backend.exe'
$resources = Join-Path $install 'backend'
foreach ($path in @($app, $sidecar, (Join-Path $install 'uninstall.exe'),
    (Join-Path $resources 'appsettings.json'), (Join-Path $resources 'wwwroot\ui\index.html'),
    (Join-Path $resources 'factory'), (Join-Path $resources 'demo-repo'))) {
  if (-not (Test-Path $path)) { throw "The install lacks $path." }
}
Done

Step '3. The installed backend runs without .NET or Node'
$work = Join-Path ([System.IO.Path]::GetTempPath()) "factory-smoke-$PID"
$state = Join-Path $work 'state'
$data = Join-Path $work 'data'
New-Item -ItemType Directory -Force -Path $state, $data | Out-Null
# The app copies the default factory/ into the data folder before it starts the backend.
Copy-Item -Path (Join-Path $resources 'factory') -Destination (Join-Path $data 'factory') -Recurse

$arguments = @(
  "--contentRoot=$resources",
  '--Factory:Hosting=Desktop',
  '--Factory:Secrets=Protected',
  "--Factory:StateDirectory=$state",
  "--Factory:DataDirectory=$data",
  "--Factory:ConfigDirectory=$(Join-Path $data 'factory')",
  "--Factory:UiDirectory=$(Join-Path $resources 'wwwroot\ui')",
  "--Factory:SourceRepository=$(Join-Path $resources 'demo-repo')"
) | ForEach-Object { '"{0}"' -f $_ }

$savedPath = $env:PATH
$savedRoot = $env:DOTNET_ROOT
$env:PATH = (($env:PATH -split ';') | Where-Object {
    $_ -and -not (Test-Path (Join-Path $_ 'dotnet.exe')) -and -not (Test-Path (Join-Path $_ 'node.exe'))
  }) -join ';'
$env:DOTNET_ROOT = $null
try {
  if (Get-Command dotnet -ErrorAction SilentlyContinue) { throw 'dotnet is still on the PATH.' }
  $log = Join-Path $work 'backend.log'
  $backend = Start-Process -FilePath $sidecar -ArgumentList $arguments -WorkingDirectory $data `
    -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru -NoNewWindow
} finally {
  $env:PATH = $savedPath
  $env:DOTNET_ROOT = $savedRoot
}

try {
  $file = Join-Path $state 'backend.json'
  Wait-Until { $backend.HasExited -or (Test-Path $file) } 'backend.json'
  if ($backend.HasExited) { throw "The backend exited with $($backend.ExitCode)." }
  $info = Get-Content $file -Raw | ConvertFrom-Json
  $url = $info.url.TrimEnd('/')
  if ($url -notmatch '^http://(127\.0\.0\.1|localhost):\d+$') { throw "The backend does not listen on loopback: $url" }

  Wait-Until {
    try { (Invoke-WebRequest "$url/healthz" -TimeoutSec 2).Content -eq 'ok' } catch { $false }
  } "$url/healthz"

  $refused = Invoke-WebRequest "$url/api/health" -SkipHttpErrorCheck -TimeoutSec 10
  if ($refused.StatusCode -ne 401) { throw "/api/health without the token answered $($refused.StatusCode), not 401." }
  $bearer = @{ Authorization = "Bearer $($info.token)" }
  $health = Invoke-WebRequest "$url/api/health" -Headers $bearer -SkipHttpErrorCheck -TimeoutSec 30
  if ($health.StatusCode -ne 200) { throw "/api/health with the token answered $($health.StatusCode), not 200." }

  $stop = Invoke-WebRequest "$url/api/backend/stop" -Method Post -Headers ($bearer + @{ 'X-Factory-Request' = '1' }) `
    -SkipHttpErrorCheck -TimeoutSec 10
  if ($stop.StatusCode -ne 202) { throw "POST /api/backend/stop answered $($stop.StatusCode), not 202." }
  Wait-Until { $backend.HasExited } 'the backend to stop'
  Write-Host "The backend answered on $url and stopped."
} catch {
  Write-Host '--- backend log ---'
  Get-Content $log, "$log.err" -ErrorAction SilentlyContinue | Write-Host
  throw
} finally {
  if (-not $backend.HasExited) { Stop-Process -Id $backend.Id -Force }
}
Done

Step '4. The installed app starts and its window shows the UI'
# window-check.ps1 finishes the first-run wizard with "Try the demo instead" and waits until the
# factory's window shows the UI, not a white page.
# The installed backend logs every request, so a failure shows what the window asked for.
$settingsFile = Join-Path $resources 'appsettings.json'
$backendSettings = Get-Content $settingsFile -Raw | ConvertFrom-Json -AsHashtable
$backendSettings.Logging.LogLevel['Microsoft.AspNetCore.Hosting.Diagnostics'] = 'Information'
$backendSettings | ConvertTo-Json -Depth 10 | Set-Content $settingsFile
$desktop = Start-Process -FilePath $app -PassThru
$appState = Join-Path $env:LOCALAPPDATA 'SoftwareFactory'
$shots = Join-Path $PSScriptRoot '..' 'smoke-screens'
New-Item -ItemType Directory -Force -Path $shots | Out-Null
try {
  # A missing WebView2 or DLL ends the process at once; give it time to fail before calling it running.
  $settled = (Get-Date).AddSeconds(15)
  while ((Get-Date) -lt $settled -and -not $desktop.HasExited) { Start-Sleep -Milliseconds 500 }
  if ($desktop.HasExited) { throw "The app exited with $($desktop.ExitCode) right after it started." }
  Write-Host 'The app is running.'
  & (Join-Path $PSScriptRoot 'window-check.ps1') -ProcessId $desktop.Id
} catch {
  Write-Host '--- app backend log ---'
  Get-Content (Join-Path $appState 'backend.log') -ErrorAction SilentlyContinue | Write-Host
  Write-Host '--- app state ---'
  Get-ChildItem $appState -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_.Name }
  Get-Content (Join-Path $appState 'desktop.json') -ErrorAction SilentlyContinue | Write-Host
  Write-Host '--- WebView2 processes and their listening ports ---'
  foreach ($process in Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'") {
    Write-Host "$($process.ProcessId) (parent $($process.ParentProcessId)): $($process.CommandLine)"
    Get-NetTCPConnection -State Listen -OwningProcess $process.ProcessId -ErrorAction SilentlyContinue |
      ForEach-Object { Write-Host "  listens on $($_.LocalAddress):$($_.LocalPort)" }
  }
  throw
} finally {
  Add-Type -AssemblyName System.Windows.Forms, System.Drawing
  $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
  try {
    [System.Drawing.Graphics]::FromImage($bitmap).CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
    $bitmap.Save((Join-Path $shots 'desktop.png'))
  } catch { Write-Host "No desktop screenshot: $_" } finally { $bitmap.Dispose() }
  $info = Join-Path $appState 'backend.json'
  if (Test-Path $info) {
    $running = Get-Content $info -Raw | ConvertFrom-Json
    Stop-Process -Id $running.processId -Force -ErrorAction SilentlyContinue
  }
  if (-not $desktop.HasExited) { Stop-Process -Id $desktop.Id -Force }
  Wait-Until { $desktop.HasExited } 'the app to end'
}
Done

# Whether the backend the app started answers: backend.json in the app's state folder and /healthz.
function Test-AppBackend {
  $file = Join-Path $appState 'backend.json'
  if (-not (Test-Path $file)) { return $false }
  try {
    $running = Get-Content $file -Raw | ConvertFrom-Json
    (Invoke-WebRequest "$($running.url.TrimEnd('/'))/healthz" -TimeoutSec 2).Content -eq 'ok'
  } catch { $false }
}

# Ends the app and the backend it started, if they still run.
function Stop-App($Desktop) {
  $file = Join-Path $appState 'backend.json'
  if (Test-Path $file) {
    $running = Get-Content $file -Raw | ConvertFrom-Json
    Stop-Process -Id $running.processId -Force -ErrorAction SilentlyContinue
  }
  if ($Desktop -and -not $Desktop.HasExited) { Stop-Process -Id $Desktop.Id -Force }
}

Step '5. The installer, run again while the app runs, replaces it and the app starts again'
# The wizard is done, so the app opens the factory at once and starts its backend.
Remove-Item (Join-Path $appState 'backend.json') -ErrorAction SilentlyContinue
$stale = Join-Path $resources 'stale-from-an-earlier-version.txt'
Set-Content -Path $stale -Value 'The installer must not leave this behind.'
$desktop = Start-Process -FilePath $app -PassThru
try {
  Wait-Until { $desktop.HasExited -or (Test-AppBackend) } 'the app to start its backend'
  if ($desktop.HasExited) { throw "The app exited with $($desktop.ExitCode) before its backend answered." }
  $backendId = (Get-Content (Join-Path $appState 'backend.json') -Raw | ConvertFrom-Json).processId
  Write-Host "The app and its backend ($backendId) run; installing again."

  $exitCode = Invoke-Setup $Installer @('/S') 'the installer run over the running app'
  if ($exitCode -ne 0) { throw "The installer, run over the running app, exited with $exitCode." }
  Wait-Until { $desktop.HasExited } 'the installer to close the app'
  Wait-Until { -not (Get-Process -Id $backendId -ErrorAction SilentlyContinue) } 'the installer to close the backend'
  foreach ($path in @($app, $sidecar, (Join-Path $resources 'appsettings.json'), (Join-Path $resources 'wwwroot\ui\index.html'))) {
    if (-not (Test-Path $path)) { throw "The install over the earlier one lacks $path." }
  }
  if (Test-Path $stale) { throw "A file of the earlier backend stayed behind: $stale" }
  if (Test-Path (Join-Path $install 'backend.old')) { throw 'The earlier backend stayed behind in backend.old.' }

  Remove-Item (Join-Path $appState 'backend.json') -ErrorAction SilentlyContinue
  $desktop = Start-Process -FilePath $app -PassThru
  Wait-Until { $desktop.HasExited -or (Test-AppBackend) } 'the app to start its backend after the install'
  if ($desktop.HasExited) { throw "The app exited with $($desktop.ExitCode) after the install over it." }
  Write-Host 'The app starts again, with its backend, after the install over it.'
} catch {
  Write-Host '--- app backend log ---'
  Get-Content (Join-Path $appState 'backend.log') -ErrorAction SilentlyContinue | Select-Object -Last 100 | Write-Host
  throw
} finally {
  Stop-App $desktop
  Wait-Until { $desktop.HasExited } 'the app to end'
}
Done

Step '6. The uninstaller removes it, and with /DELETEAPPDATA the factory's data'
# NSIS's uninstaller copies itself to %TEMP% and returns at once, so wait for its work.
$null = Invoke-Setup (Join-Path $install 'uninstall.exe') @('/S', '/DELETEAPPDATA') 'the uninstaller'
Wait-Until { -not (Test-Path "HKCU:\$UninstallKey") } 'the uninstaller to remove the registration'
Wait-Until { -not (Test-Path $app) -and -not (Test-Path $sidecar) } 'the uninstaller to remove the app'
Wait-Until { -not (Test-Path $appState) } "the uninstaller to remove $appState"
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Done

Write-Host 'The Windows installer installs, runs, installs over itself and uninstalls without admin rights.'
