<#
.SYNOPSIS
  Makes the release's setup.exe fail partway, and checks that the version
  installed before is put back and started again. Under a minute.

.DESCRIPTION
  Builds installer\AIUsage.iss with a stand-in for the app and under another
  name ("AI Usage Setup Test"), so the real app, its shortcut, its Installed
  apps entry and its data are never touched. It installs that to
  %LOCALAPPDATA%\Programs, updates it, breaks it, and removes it again.

  Needs Inno Setup 6, as Package-Release.ps1 does.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\Test-Setup.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$name = 'AI Usage Setup Test'
$id = 'AIUsageSetupTest'
$app = Join-Path $env:LOCALAPPDATA "Programs\$name"
$exe = Join-Path $app 'AIUsage.exe'
$key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\${id}_is1"
$link = Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$work = Join-Path $env:TEMP ('setup-test-' + [Guid]::NewGuid().ToString('N'))
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
  Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is not installed. Install it with: winget install --id JRSoftware.InnoSetup -e --scope user' }

$script:failed = 0
function Check([string]$what, [bool]$ok) {
  if (-not $ok) { $script:failed++ }
  Write-Host ("  {0}  {1}" -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what)
}
function New-Setup([string]$version, [string[]]$more = @()) {
  $from = Join-Path $work "build-$version"
  New-Item -ItemType Directory -Force $from | Out-Null
  Copy-Item (Join-Path $work 'AIUsage.exe') $from -Force
  Set-Content (Join-Path $from 'version.txt') $version
  Set-Content (Join-Path $from "only-$version.txt") $version
  $arguments = @('/Q', "/DAppVersion=$version", "`"/DSourceDir=$from`"", "/DAppId=$id", "`"/DAppName=$name`"", "`"/O$work`"") + $more + "`"$(Join-Path $root 'installer\AIUsage.iss')`""
  $p = Start-Process $iscc $arguments -WindowStyle Hidden -PassThru
  $null = $p.Handle
  $p
}
# Not Start-Process -Wait, which also waits for the app the setup starts again.
function Invoke-Setup([string]$setup) {
  $p = Start-Process $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
  $null = $p.Handle
  if (-not $p.WaitForExit(60000)) { $p.Kill(); throw "$setup did not end." }
  $p.ExitCode
}
function Get-Installed { if (Test-Path "$app\version.txt") { Get-Content "$app\version.txt" } else { 'nothing' } }
function Get-Running { @(Get-Process AIUsage -ErrorAction SilentlyContinue | Where-Object { $_.Path -ieq $exe }) }
function Stop-Running { Get-Running | ForEach-Object { Stop-Process -Id $_.Id -Force; $_.WaitForExit(5000) | Out-Null } }
function Check-Old {
  Check 'the old version is in place, whole' ((Get-Installed) -eq '1.0.0' -and (Test-Path "$app\only-1.0.0.txt") -and (Test-Path "$app\unins000.dat"))
  Check 'nothing of the new one is' (-not (Test-Path "$app\only-3.0.0.txt") -and -not (Test-Path "$app\only-2.0.0.txt"))
  Check 'its shortcut and its Installed apps entry are too' ((Test-Path $link) -and (Get-ItemProperty $key).DisplayVersion -eq '1.0.0')
}
function Check-Tidy { Check 'nothing left beside it' (-not (Test-Path "$app.old")) }

if (Test-Path $app) { throw "$app is already there. Remove it first." }
New-Item -ItemType Directory -Force $work | Out-Null
try {
  # Stands in for the app: it only has to stay running.
  Add-Type -OutputType WindowsApplication -OutputAssembly (Join-Path $work 'AIUsage.exe') -TypeDefinition 'class P { static void Main() { System.Threading.Thread.Sleep(120000); } }'
  foreach ($p in @((New-Setup '1.0.0'), (New-Setup '2.0.0'), (New-Setup '3.0.0' '/DFailMidway'))) {
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw "Inno Setup failed with exit code $($p.ExitCode)" }
  }
  $one, $two, $broken = '1.0.0', '2.0.0', '3.0.0' | ForEach-Object { Join-Path $work "$id-$_-win-x64-setup.exe" }

  Write-Host 'A first install'
  Check 'it goes in' ((Invoke-Setup $one) -eq 0 -and (Get-Installed) -eq '1.0.0')

  Write-Host 'An update that fails partway'
  Start-Process $exe -WorkingDirectory $app
  Check 'it says so' ((Invoke-Setup $broken) -ne 0)
  Check-Old
  Check 'the app is started again' ((Get-Running).Count -eq 1)
  Check-Tidy

  Write-Host 'An installed file held open'
  $lock = [IO.File]::Open("$app\version.txt", 'Open', 'Read', 'Read')
  $code = Invoke-Setup $two
  $lock.Dispose()
  Check 'it says so' ($code -ne 0)
  Check-Old
  Check 'the app is started again' ((Get-Running).Count -eq 1)
  Check-Tidy

  Write-Host 'After an update cut off with half its files copied'
  Stop-Running
  Rename-Item $app "$name.old"
  New-Item -ItemType Directory $app | Out-Null
  Set-Content "$app\only-3.0.0.txt" 'half'
  Check 'the next one that fails still finds the old version' ((Invoke-Setup $broken) -ne 0)
  Check-Old
  Check-Tidy

  Write-Host 'An update'
  Start-Process $exe -WorkingDirectory $app
  Check 'it goes in' ((Invoke-Setup $two) -eq 0 -and (Get-Installed) -eq '2.0.0')
  Check 'none of the old one is left' (-not (Test-Path "$app\only-1.0.0.txt"))
  Check 'the entry says so' ((Get-ItemProperty $key).DisplayVersion -eq '2.0.0')
  Check-Tidy

  Write-Host 'Uninstall'
  Start-Process "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES' -Wait
  for ($i = 0; $i -lt 20 -and (Test-Path $app); $i++) { Start-Sleep -Milliseconds 250 }
  Check 'the folder, the shortcut and the entry are gone' (-not (Test-Path $app) -and -not (Test-Path $link) -and -not (Test-Path $key))
}
finally {
  Stop-Running
  if (Test-Path "$app\unins000.exe") { Start-Process "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES' -Wait }
  foreach ($left in $app, "$app.old", $link, $key, $work) { if (Test-Path $left) { Remove-Item $left -Recurse -Force -ErrorAction SilentlyContinue } }
}
if ($script:failed) { Write-Host "$($script:failed) FAILED" -ForegroundColor Red; exit 1 }
Write-Host 'All passed' -ForegroundColor Green
