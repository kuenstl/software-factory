#Requires -Version 7
<#
.SYNOPSIS
  Uses the installed app's windows as a person would (REQ-017 AC1, AC2, AC5): finishes the first-run
  wizard with "Try the demo instead" and waits until the factory's window shows the UI ("Needs you"),
  not a white page.

.DESCRIPTION
  smoke-windows.ps1 runs this after it started the app. It reads and clicks the windows through
  Windows UI Automation, which sees WebView2's pages through their accessibility tree, so the app
  needs no test hook. On failure it prints what each of the app's windows shows.
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [int] $ProcessId,
  [int] $TimeoutSeconds = 120
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$automation = [System.Windows.Automation.AutomationElement]
$tree = [System.Windows.Automation.TreeScope]

function AppWindows {
  $condition = New-Object System.Windows.Automation.PropertyCondition ($automation::ProcessIdProperty, $ProcessId)
  @($automation::RootElement.FindAll($tree::Children, $condition))
}

function Find([string] $WindowName, [string] $ElementName) {
  foreach ($window in AppWindows) {
    if ($window.Current.Name -ne $WindowName) { continue }
    foreach ($element in $window.FindAll($tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
      if ($element.Current.Name -like "*$ElementName*") { return $element }
    }
  }
  $null
}

function WaitFor([string] $What, [scriptblock] $Find) {
  $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
  while ((Get-Date) -lt $deadline) {
    $found = & $Find
    if ($found) { return $found }
    Start-Sleep -Milliseconds 500
  }
  Show-Windows
  throw "Timed out after $TimeoutSeconds s waiting for $What."
}

# What each of the app's windows shows: its name and the names of its first elements.
function Show-Windows {
  foreach ($window in AppWindows) {
    Write-Host "Window '$($window.Current.Name)' ($($window.Current.ClassName))"
    $seen = 0
    foreach ($element in $window.FindAll($tree::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
      Write-Host "  $($element.Current.ControlType.ProgrammaticName): '$($element.Current.Name)'"
      $text = $null
      if ($element.TryGetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern, [ref] $text)) {
        Write-Host "    text: $($text.DocumentRange.GetText(600))"
      }
      if (++$seen -ge 60) { break }
    }
    if ($seen -eq 0) { Write-Host '  (no elements)' }
  }
}

$demo = WaitFor 'the first-run wizard' { Find 'Set up Software Factory' 'Try the demo instead' }
Write-Host 'The first-run wizard is open; choosing "Try the demo instead".'
$demo.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

$null = WaitFor 'the factory window to show "Needs you"' { Find 'Software Factory' 'Needs you' }
Show-Windows
Write-Host 'The factory window shows the UI.'
