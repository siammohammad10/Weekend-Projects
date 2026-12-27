# Runs the real programs on this PC's desktop and checks what the smaller tests can't: that the times are right,
# two apps paused at once, midnight, bedtime's gray screen, the tray icon, a damaged history file, a year of data,
# other languages, and hundreds of random clicks. Every check runs, and the script fails at the end if any did.
param([string]$Only = $env:HEARTH_ONLY, [string]$Programs = 'out', [string]$Shots = 'renders/system', [string]$TestDll = 'tests/Hearth.Tests/bin/Release/net10.0/Hearth.Tests.dll')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Collections.Generic; using System.Text; using System.Runtime.InteropServices;
public static class S {
  [StructLayout(LayoutKind.Sequential, Size = 40)] struct INPUT { public uint type; }
  delegate bool E(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumWindows(E e, IntPtr p);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern uint SendInput(uint n, [In] INPUT[] i, int s);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string t);
  [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
  [DllImport("Magnification.dll")] static extern bool MagInitialize();
  [DllImport("Magnification.dll")] static extern bool MagGetFullscreenColorEffect([Out] float[] m);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
  public static void Click(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(80); mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(80); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
  public static IntPtr Tracker() => FindWindowW("HearthTracker", null);
  public static float[] Color() { MagInitialize(); var m = new float[25]; return MagGetFullscreenColorEffect(m) ? m : null; }
  public static IntPtr Find(string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, _) => { var s = new StringBuilder(200); GetWindowText(h, s, 200); if (s.ToString() == title && IsWindowVisible(h)) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
  public static void Front(IntPtr h) { SendInput(1, new INPUT[1], Marshal.SizeOf<INPUT>()); SetForegroundWindow(h); }
}
'@
New-Item -ItemType Directory -Force $Shots | Out-Null
$tracker = (Resolve-Path (Join-Path $Programs 'Hearth.Tracker.exe')).Path
$dashboard = (Resolve-Path (Join-Path $Programs 'Hearth.exe')).Path
$failed = 0

function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = [System.Drawing.Bitmap]::new($b.Width, $b.Height)
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $bmp.Size)
  $bmp.Save((Join-Path (Resolve-Path $Shots) "$name.png")); $bmp.Dispose()
}
function Wait($what, $seconds, $check) {
  $w = [Diagnostics.Stopwatch]::StartNew()
  while ($w.Elapsed.TotalSeconds -lt $seconds) { if (& $check) { return }; Start-Sleep -Milliseconds 50 }
  throw "timed out waiting for $what"
}
function Reset-Programs { Get-Process Hearth, Hearth.Tracker, notepad, charmap -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 600 }
function Check($name, $body) {
  if ($Only -and $name -notmatch $Only) { return }
  Reset-Programs
  try { $info = & $body; "SYS ok    $name$(if ($info) { ": $($info -join '; ')" })" }
  catch { $script:failed++; "SYS FAIL  $name`: $($_.Exception.Message)"; try { Shot "fail-$($script:failed)" } catch { } }
  finally { Remove-Item Env:HEARTH_TEST_UTC_OFFSET -ErrorAction SilentlyContinue }
}
function Test-Data { dotnet $TestDll @args; if ($LASTEXITCODE -ne 0) { throw "test data failed: $args" } }
function NewDb { Join-Path ([IO.Path]::GetTempPath()) "sys-$([guid]::NewGuid().ToString('N')).db" }
function Track($db, $seconds) { Start-Process $tracker -ArgumentList '--db', $db, '--exit-after', $seconds -PassThru }
function Open($exe, $x) {
  $p = Start-Process $exe -PassThru
  $w = [Diagnostics.Stopwatch]::StartNew()
  while ($p.MainWindowHandle -eq 0 -and $w.Elapsed.TotalSeconds -lt 15) { Start-Sleep -Milliseconds 50; $p.Refresh() }
  [S]::MoveWindow($p.MainWindowHandle, $x, 60, 430, 480, $true) | Out-Null
  [pscustomobject]@{ Process = $p; Window = $p.MainWindowHandle; Path = $p.MainModule.FileName; Paused = "$($p.MainModule.FileVersionInfo.FileDescription.Trim()) is paused" }
}
function Seconds($db, $path) { [int]((dotnet $TestDll --dump $db | Where-Object { $_ -like "app|$path|*" }) -split '\|')[2] }
# Whether Windows received a notification, from its own record of them. (They may not pop up on a machine set to Do Not Disturb.)
function Notified($text) {
  $from = Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Notifications'
  foreach ($f in 'wpndatabase.db', 'wpndatabase.db-wal') {
    $path = Join-Path $from $f
    if (-not (Test-Path $path)) { continue }
    $s = [IO.File]::Open($path, 'Open', 'Read', 'ReadWrite, Delete')
    $m = [IO.MemoryStream]::new(); $s.CopyTo($m); $s.Dispose()
    if ([Text.Encoding]::UTF8.GetString($m.ToArray()).Contains($text)) { return $true }
  }
  $false
}
function Has($window, $text) {
  $root = [Windows.Automation.AutomationElement]::FromHandle($window)
  $c = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $text)
  $null -ne $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)
}

Check 'the times are right' {
  $db = NewDb
  $a = Open notepad.exe 20; $b = Open charmap.exe 480
  [S]::Front($a.Window)
  $t = Track $db 60
  Start-Sleep -Seconds 30
  $handles = (Get-Process -Id $t.Id).HandleCount
  [S]::Front($b.Window); Start-Sleep -Seconds 20
  $t.WaitForExit(30000) | Out-Null
  $na = Seconds $db $a.Path; $nb = Seconds $db $b.Path
  if ([Math]::Abs($na - 30) -gt 2) { throw "Notepad was in front for 30 s but got $na s" }
  if ([Math]::Abs($nb - 30) -gt 2) { throw "Character Map was in front for 30 s but got $nb s" }
  "30 s and 30 s came out as $na s and $nb s"
}

Check 'turning the PC on counts as an unlock, once' {
  $db = NewDb
  function Unlocks { [int]((dotnet $TestDll --dump $db | Where-Object { $_ -like 'unlocks|*' }) -split '\|')[1] }
  (Track $db 4).WaitForExit(20000) | Out-Null; $first = Unlocks
  (Track $db 4).WaitForExit(20000) | Out-Null; $second = Unlocks
  # This machine signed in a few minutes ago. Just after midnight that can be yesterday.
  if ($first -ne 1 -and [DateTime]::UtcNow.Hour -gt 0) { throw "counted $first" }
  if ($second -ne $first) { throw "counted it again: $first, then $second" }
  "$first, and still $second after starting the tracker again"
}

Check 'a game nobody has played yet can be found, added and paused' {
  # A stand-in for a Steam game: two copies of Character Map in a folder that Steam's files point to.
  $steam = 'C:\HearthTestSteam'; $game = "$steam\steamapps\common\Test Rocket"
  New-Item -ItemType Directory -Force "$game\bin\en-US", "$game\en-US" | Out-Null
  Copy-Item C:\Windows\System32\charmap.exe "$game\bin\rocket.exe"; Copy-Item C:\Windows\System32\charmap.exe "$game\launcher.exe"
  $mui = Get-ChildItem C:\Windows\System32\en-US\charmap.exe.mui -ErrorAction SilentlyContinue
  if ($mui) { Copy-Item $mui "$game\bin\en-US\rocket.exe.mui"; Copy-Item $mui "$game\en-US\launcher.exe.mui" }
  Set-Content "$steam\steamapps\appmanifest_99.acf" '"AppState" { "appid" "99" "name" "Test Rocket" "installdir" "Test Rocket" }'
  New-Item -Force 'HKCU:\Software\Valve\Steam' | Out-Null
  Set-ItemProperty 'HKCU:\Software\Valve\Steam' SteamPath 'c:/HearthTestSteam'
  $list = Join-Path ([IO.Path]::GetTempPath()) 'installed.txt'
  Start-Process $dashboard -ArgumentList '--installed', $list -Wait
  $all = @(Get-Content $list)
  $all | Select-Object -First 60 | ForEach-Object { Write-Host "   $_" }
  if (-not ($all -like 'game|Test Rocket|Steam|*\bin\rocket.exe')) { throw 'the game was not found' }
  if (-not ($all -like 'app|Google Chrome|*chrome.exe')) { throw 'Chrome was not found in the Start menu' }

  # Add it the way a person does: open the list, search, click it, add the timer.
  $db = NewDb
  $d = Start-Process $dashboard -ArgumentList '--db', $db, '--page', 'timers' -PassThru
  Wait 'the dashboard' 20 { [S]::Find('Hearth') -ne 0 }
  $board = [Windows.Automation.AutomationElement]::FromHandle([S]::Find('Hearth'))
  function Part($name) { $board.FindFirst([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)) }
  function Push($name) { Wait $name 20 { $null -ne (Part $name) }; (Part $name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700 }
  Push 'Add another app or game'
  Wait 'the list of apps' 40 { $null -ne (Part 'Test Rocket') -or $null -ne (Part 'Google Chrome') }
  Shot 'add-app'
  $edit = $board.FindFirst([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Edit))
  $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('rock')
  Start-Sleep -Milliseconds 500; Shot 'add-app-search'
  if ($null -ne (Part 'Google Chrome')) { throw 'the search did not narrow the list' }
  Push 'Test Rocket'; Shot 'add-app-timer'
  Push 'Add timer'; Start-Sleep 1; Shot 'add-app-done'
  $timer = dotnet $TestDll --dump $db | Where-Object { $_ -like 'timer|*' }
  if ($timer -notlike '*rocket.exe|60|0') { throw "the timer is '$timer'" }
  Reset-Programs

  # Another program in the game's folder counts as the game, and gets covered when the time is up.
  $db = NewDb
  Test-Data --set $db game "$game\bin\rocket.exe" 'Test Rocket' $game
  $l = Start-Process "$game\launcher.exe" -PassThru
  Wait 'the launcher' 15 { $l.Refresh(); $l.MainWindowHandle -ne 0 }
  $t = Track $db 60
  [S]::Front($l.MainWindowHandle)
  Wait 'the cover' 30 { [S]::Find('Test Rocket is paused') -ne 0 }
  Start-Sleep 1; Shot 'game-paused'
  Stop-Process -Id $l.Id -Force
  Remove-Item 'HKCU:\Software\Valve\Steam' -Recurse -Force
  "$($all.Count) apps and games listed"
}

Check 'the tracker does not grow or leak' {
  $db = NewDb
  $a = Open notepad.exe 20; $b = Open charmap.exe 480
  $t = Track $db 100
  Start-Sleep -Seconds 12; $t.Refresh()
  $h1 = $t.HandleCount; $m1 = $t.PrivateMemorySize64 / 1MB; $c1 = $t.TotalProcessorTime.TotalMilliseconds
  for ($i = 0; $i -lt 70; $i++) { [S]::Front($(if ($i % 2) { $a.Window } else { $b.Window })); Start-Sleep -Seconds 1 }
  $t.Refresh()
  $h2 = $t.HandleCount; $m2 = $t.PrivateMemorySize64 / 1MB; $c2 = $t.TotalProcessorTime.TotalMilliseconds
  if ($h2 - $h1 -gt 25) { throw "handles went from $h1 to $h2" }
  if ($m2 - $m1 -gt 2) { throw ("memory went from {0:N1} to {1:N1} MB" -f $m1, $m2) }
  "handles {0} to {1}, memory {2:N1} to {3:N1} MB, {4:N2}% of one processor" -f $h1, $h2, $m1, $m2, (($c2 - $c1) / 700)
}

Check 'Focus mode pauses two apps at once' {
  $db = NewDb
  $a = Open notepad.exe 20; $b = Open charmap.exe 480
  Test-Data --set $db focus $a.Path $b.Path
  $t = Track $db 90
  [S]::Front($a.Window); Wait 'the first cover' 15 { [S]::Find($a.Paused) -ne 0 }
  [S]::Front($b.Window); Wait 'the second cover' 15 { [S]::Find($b.Paused) -ne 0 }
  Start-Sleep -Seconds 1
  if ([S]::Find($a.Paused) -eq 0) { throw 'the first cover went away' }
  Shot 'focus-two-apps'
}

Check 'a used-up timer ends at midnight' {
  # Choose a time zone where the next midnight is 60 to 120 seconds away.
  $now = [DateTimeOffset]::UtcNow
  $target = [int][Math]::Floor($now.TimeOfDay.TotalMinutes) + 2
  $offset = 1440 - $target; if ($offset -gt 720) { $offset -= 1440 }
  $env:HEARTH_TEST_UTC_OFFSET = "$offset"
  $db = NewDb
  $a = Open notepad.exe 20
  Test-Data --timer $db $a.Path 1 60
  $t = Track $db 170
  [S]::Front($a.Window); Wait 'the cover' 20 { [S]::Find($a.Paused) -ne 0 }
  Wait 'midnight to take the cover away' 140 { [S]::Find($a.Paused) -eq 0 }
  $left = ([DateTimeOffset]::UtcNow.AddMinutes($offset)).TimeOfDay
  if ($left.TotalMinutes -gt 5) { throw "the cover went at $left, before midnight" }
  if ([S]::Tracker() -eq 0) { throw 'the tracker stopped' }
  "the cover went {0:N1} s after midnight" -f $left.TotalSeconds
}

Check 'bedtime turns the screen gray, and quitting brings the color back' {
  $db = NewDb
  $before = [S]::Color(); if ($null -eq $before) { throw "this PC doesn't report the screen's color effect" }
  Test-Data --set $db bedtime
  $t = Track $db 60
  Wait 'gray' 10 { [Math]::Abs([S]::Color()[0] - 0.299) -lt 0.01 }
  Test-Data --set $db bedtime-off
  Wait 'color after turning bedtime off' 10 { [S]::Color()[0] -eq 1 }
  Test-Data --set $db bedtime
  Wait 'gray again' 10 { [Math]::Abs([S]::Color()[0] - 0.299) -lt 0.01 }
  & $tracker --quit
  Wait 'color after quitting' 10 { [S]::Color()[0] -eq 1 }
}

Check 'the tray icon opens one dashboard, and a notification opens its page' {
  $db = NewDb
  Test-Data --fixture $db
  Test-Data --set $db setting report.on 1
  # Nine in the morning, so the weekly report is due.
  $offset = 9 * 60 - [int][DateTimeOffset]::UtcNow.TimeOfDay.TotalMinutes; if ($offset -lt -720) { $offset += 1440 }
  $env:HEARTH_TEST_UTC_OFFSET = "$offset"
  $t = Track $db 60
  Start-Sleep -Seconds 4
  Shot 'report-notification'
  if (-not (dotnet $TestDll --dump $db | Where-Object { $_ -match '^setting\|report.shown\|\d{4}-' })) { throw "the weekly report wasn't offered" }
  $w = [S]::Tracker()
  Wait 'the notification' 15 { Notified 'a day last week' }
  [S]::PostMessageW($w, 0x8001, 0, 0x405) | Out-Null   # a click on the notification
  Wait 'the dashboard' 20 { [S]::Find('Hearth') -ne 0 }
  Wait 'the report page' 10 { Has ([S]::Find('Hearth')) 'Most used, average a day' }
  [S]::PostMessageW($w, 0x8001, 0, 0x202) | Out-Null   # a click on the icon
  Start-Sleep -Seconds 5
  $n = @(Get-Process Hearth | Where-Object MainWindowTitle -eq 'Hearth').Count
  if ($n -ne 1) { throw "$n dashboards are open" }
  Shot 'opened-from-tray'
}

Check 'the 5-minute warning shows' {
  $db = NewDb
  $a = Open notepad.exe 20
  Test-Data --timer $db $a.Path 10 298
  $t = Track $db 40
  [S]::Front($a.Window)
  Wait 'the notification' 25 { Notified 'minutes left for Notepad today.' }
  Shot 'warning'
}

Check 'downtime is announced 5 minutes before' {
  $db = NewDb
  Test-Data --set $db downtime-soon
  $t = Track $db 40
  Wait 'the notification' 25 { Notified 'only the apps you allow will work' }
}

Check 'Start with Windows turns off and on again' {
  $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
  $d = Start-Process $dashboard -ArgumentList '--db', (NewDb), '--page', 'settings' -PassThru
  Wait 'the window' 20 { [S]::Find('Hearth') -ne 0 }
  Start-Sleep -Seconds 2
  function Flip {
    $root = [Windows.Automation.AutomationElement]::FromHandle([S]::Find('Hearth'))
    $c = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Start with Windows')
    $r = $null
    foreach ($e in $root.FindAll([Windows.Automation.TreeScope]::Descendants, $c)) { if ($e.Current.ControlType -eq [Windows.Automation.ControlType]::CheckBox) { $r = $e.Current.BoundingRectangle } }
    if (-not $r) { throw 'no switch' }
    [S]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
    Start-Sleep -Seconds 1
  }
  Flip
  if ((Get-ItemProperty $run).Hearth) { throw 'it is still on' }
  Flip
  $v = (Get-ItemProperty $run).Hearth
  if ($v -ne "`"$tracker`"") { throw "it would start $v" }
}

Check 'a damaged history file is set aside' {
  $dir = Join-Path ([IO.Path]::GetTempPath()) "damaged-$([guid]::NewGuid().ToString('N'))"
  New-Item -ItemType Directory $dir | Out-Null
  $db = Join-Path $dir 'usage.db'
  [IO.File]::WriteAllBytes($db, [byte[]](1..20000 | ForEach-Object { $_ % 251 }))
  $t = Track $db 5
  $t.WaitForExit(20000) | Out-Null
  if (@(Get-ChildItem $dir -Filter 'usage-damaged-*.db').Count -ne 1) { throw "the damaged file wasn't kept" }
  Test-Data --dump $db | Out-Null
}

Check 'reopening the dashboard starts counting again while Chrome has its own copy running' {
  $psi = [Diagnostics.ProcessStartInfo]::new($tracker)
  $psi.ArgumentList.Add('chrome-extension://kpghpjoigdhnhclnkjgomobmikopcgil/')
  $psi.ArgumentList.Add('--db'); $psi.ArgumentList.Add((NewDb))
  $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false
  $browserCopy = [Diagnostics.Process]::Start($psi)
  Start-Sleep -Seconds 1
  $d = Start-Process $dashboard -PassThru
  try { Wait 'the tracker' 20 { [S]::Tracker() -ne 0 } }
  catch {
    $list = (Get-CimInstance Win32_Process -Filter "Name like 'Hearth%'" | ForEach-Object { "$($_.ProcessId) from $($_.ParentProcessId): $($_.CommandLine)" }) -join ' | '
    $m = $null; $held = [Threading.Mutex]::TryOpenExisting('Local\Hearth.Tracker', [ref]$m)
    throw "the tracker didn't start. Running: $list. Its mutex exists: $held. Logs: $((Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Hearth') -Filter *.log | Get-Content -Raw) -join ' '). Files: $((Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Hearth') | ForEach-Object { "$($_.Name) $($_.Length)" }) -join ', '). Crashes: $((Get-WinEvent -FilterHashtable @{LogName='Application'; Level=2} -MaxEvents 6 -ErrorAction SilentlyContinue | ForEach-Object { $_.Message.Substring(0, [Math]::Min(500, $_.Message.Length)) }) -join ' || ')"
  }
}

$fixture = NewDb; Test-Data --fixture $fixture
$empty = NewDb
$big = NewDb; Test-Data --big $big
foreach ($m in @(
    @('a normal history', $fixture, 'en-US', 'dark', 500, 1), @('a normal history again', $fixture, 'en-US', 'light', 400, 2),
    @('a new PC with nothing counted', $empty, 'en-US', 'dark', 250, 3), @('over a year of data', $big, 'en-US', 'dark', 250, 4),
    @('Bangla', $fixture, 'bn-BD', 'dark', 120, 5), @('German', $fixture, 'de-DE', 'light', 120, 6), @('Arabic', $fixture, 'ar-SA', 'dark', 120, 7))) {
  $name, $db, $culture, $theme, $clicks, $seed = $m
  Check "random clicks, $name" {
    $report = Join-Path ([IO.Path]::GetTempPath()) "monkey-$seed.txt"
    $p = Start-Process $dashboard -ArgumentList '--db', $db, '--culture', $culture, '--theme', $theme, '--monkey', "$report,$clicks,$seed" -PassThru
    if (-not $p.WaitForExit(150000)) { throw 'it got stuck' }
    if ($p.ExitCode -ne 0) { throw $(if (Test-Path $report) { Get-Content $report -Raw } else { "it crashed with code $($p.ExitCode)" }) }
    (Get-Content $report -Raw).Trim()
  }
}

Reset-Programs
$log = Join-Path $env:LOCALAPPDATA 'Hearth\tracker.log'
if (Test-Path $log) { 'SYS tracker.log has entries:'; Get-Content $log -Tail 40 | ForEach-Object { "SYS   $_" } } else { 'SYS ok    the tracker logged no errors' }
if ($failed) { throw "$failed system checks failed" }
