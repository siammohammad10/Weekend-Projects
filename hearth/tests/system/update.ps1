# Updates an older release to this one, the way a person would, with everything running: an open dashboard, the
# tracker, and a browser that keeps starting the tracker for the extension. History and settings have to survive.
param([string]$Setup, [string[]]$From = @('0.7.0', '0.10.0'), [string]$TestDll = 'tests/Hearth.Tests/bin/Release/net10.0/Hearth.Tests.dll')
$ErrorActionPreference = 'Stop'
$app = Join-Path $env:LOCALAPPDATA 'Programs\Hearth'
$db = Join-Path $env:LOCALAPPDATA 'Hearth\usage.db'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$hostKey = 'HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.siammohammad10.hearth'
function Install($file) {
  $p = Start-Process $file -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$env:RUNNER_TEMP\update.log" -PassThru
  if (-not $p.WaitForExit(120000)) { Get-Content "$env:RUNNER_TEMP\update.log" -Tail 30; throw 'Setup got stuck' }
  if ($p.ExitCode -ne 0) { Get-Content "$env:RUNNER_TEMP\update.log" -Tail 30; throw "Setup failed with code $($p.ExitCode)" }
}
foreach ($v in $From) {
  Get-Process Hearth, Hearth.Tracker -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep 1
  Remove-Item (Split-Path $db) -Recurse -Force -ErrorAction SilentlyContinue
  $old = Join-Path $env:RUNNER_TEMP "Hearth-$v-Setup.exe"
  Invoke-WebRequest "https://github.com/siammohammad10/Weekend-Projects/releases/download/hearth-v$v/Hearth-$v-Setup.exe" -OutFile $old
  Install $old
  Start-Sleep 4
  & (Join-Path $app 'Hearth.Tracker.exe') --quit; Start-Sleep 2
  # A day of use, a timer and a setting that the update has to keep.
  $note = 'C:\Windows\System32\notepad.exe'
  Start-Process (Join-Path $app 'Hearth.Tracker.exe'); Start-Sleep 2
  dotnet $TestDll --timer $db $note 30 120
  dotnet $TestDll --set $db setting startup 0
  Remove-ItemProperty $run -Name Hearth -ErrorAction SilentlyContinue
  Start-Process (Join-Path $app 'Hearth.exe'); Start-Sleep 4
  # A browser with the extension: start the host again whenever it's gone, if the browser can still find it.
  $browser = Start-Job -ArgumentList $app, $hostKey { param($app, $key)
    while ($true) {
      if (Test-Path $key) {
        try {
          $psi = [Diagnostics.ProcessStartInfo]::new((Join-Path $app 'Hearth.Tracker.exe'), 'chrome-extension://kpghpjoigdhnhclnkjgomobmikopcgil/')
          $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false
          [Diagnostics.Process]::Start($psi).WaitForExit()
        } catch { }
      }
      Start-Sleep -Milliseconds 20
    }
  }
  Start-Sleep 3
  Install $Setup
  Start-Sleep 5
  Stop-Job $browser; Remove-Job $browser -Force
  $got = (Get-Item (Join-Path $app 'Hearth.exe')).VersionInfo.ProductVersion
  if ($got -notlike "$env:VERSION*") { throw "After updating, Hearth.exe is version $got" }
  $trackerVersion = (Get-Item (Join-Path $app 'Hearth.Tracker.exe')).VersionInfo.ProductVersion
  if ($trackerVersion -notlike "$env:VERSION*") { throw "After updating, the tracker is version $trackerVersion" }
  if (-not (Get-Process Hearth.Tracker -ErrorAction SilentlyContinue)) { throw "The tracker isn't running after the update" }
  $dump = dotnet $TestDll --dump $db
  if (-not ($dump -like "app|$note|*")) { throw 'The history is gone' }
  if (-not ($dump -like "timer|$note|30|*")) { throw 'The timer is gone' }
  if ((Get-ItemProperty $run -ErrorAction SilentlyContinue).Hearth) { throw 'The update turned Start with Windows back on' }
  if (-not (Test-Path $hostKey)) { throw 'The browser entry is missing after the update' }
  "SYS ok    updating from $v keeps the history, the timer and the settings, with a browser and the dashboard open"
}
Get-Process Hearth, Hearth.Tracker -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
$u = Start-Process (Join-Path $app 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES' -PassThru
$u.WaitForExit()
for ($i = 0; $i -lt 30 -and (Test-Path (Join-Path $app 'Hearth.exe')); $i++) { Start-Sleep -Seconds 1 }
Remove-Item (Split-Path $db) -Recurse -Force -ErrorAction SilentlyContinue
