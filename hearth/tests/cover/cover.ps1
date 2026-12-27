# Runs the real tracker and the real paused screen against Notepad on this PC's desktop, and checks that
# the cover appears on time, sits exactly on the window, stays out of other apps' way, and that its buttons work.
param([string]$Programs = 'out', [string]$Shots = 'renders/cover', [string]$TestDll = 'tests/Hearth.Tests/bin/Release/net10.0/Hearth.Tests.dll')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public static class W {
  public struct R { public int L, T, Rt, B; public override string ToString() => $"{L},{T} {Rt - L}x{B - T}"; }
  public struct P { public int X, Y; }
  [StructLayout(LayoutKind.Sequential, Size = 40)] struct INPUT { public uint type; }
  delegate bool E(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern bool EnumWindows(E e, IntPtr p);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll")] static extern uint SendInput(uint n, [In] INPUT[] i, int s);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out R r, int s);
  public static IntPtr Find(string title) { IntPtr f = IntPtr.Zero; EnumWindows((h, _) => { var s = new StringBuilder(200); GetWindowText(h, s, 200); if (s.ToString() == title && IsWindowVisible(h)) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
  public static void Front(IntPtr h) { SendInput(1, new INPUT[1], Marshal.SizeOf<INPUT>()); SetForegroundWindow(h); }
  public static R Bounds(IntPtr h) { R r; DwmGetWindowAttribute(h, 9, out r, 16); return r; }
  public static IntPtr At(int x, int y) => GetAncestor(WindowFromPoint(new P { X = x, Y = y }), 2);
}
'@
[W]::SetProcessDPIAware() | Out-Null
New-Item -ItemType Directory -Force $Shots | Out-Null

function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = [System.Drawing.Bitmap]::new($b.Width, $b.Height)
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $bmp.Size)
  $bmp.Save((Join-Path (Resolve-Path $Shots) "$name.png")); $bmp.Dispose()
}
function Wait($what, $seconds, $check) {
  $w = [Diagnostics.Stopwatch]::StartNew()
  while ($w.Elapsed.TotalSeconds -lt $seconds) { if (& $check) { return $w.ElapsedMilliseconds }; Start-Sleep -Milliseconds 20 }
  Shot 'failed'
  $log = Join-Path $env:LOCALAPPDATA 'Hearth\tracker.log'; if (Test-Path $log) { Get-Content $log -Tail 20 | Out-Host }
  throw "Timed out waiting: $what"
}
function Click($cover, $name) {
  $root = [Windows.Automation.AutomationElement]::FromHandle($cover)
  $c = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
  $b = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)
  if (-not $b) { Shot 'failed'; throw "No button called $name" }
  $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Says($cover, $text) {
  $root = [Windows.Automation.AutomationElement]::FromHandle($cover)
  $c = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $text)
  if (-not $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)) { Shot 'failed'; throw "The cover doesn't say: $text" }
}
function Open-Notepad {
  $p = Start-Process notepad.exe -PassThru
  Wait 'Notepad to open' 15 { $p.Refresh(); $p.MainWindowHandle -ne 0 } | Out-Null
  [W]::MoveWindow($p.MainWindowHandle, 60, 40, 760, 560, $true) | Out-Null
  $p.MainWindowHandle
}
function Start-Tracker($kind, $app) {
  $db = Join-Path ([IO.Path]::GetTempPath()) "cover-$([guid]::NewGuid().ToString('N')).db"
  dotnet $TestDll --rule $db $kind $app
  if ($LASTEXITCODE -ne 0) { throw 'No test data' }
  $script:tracker = Start-Process (Join-Path $Programs 'Hearth.Tracker.exe') -ArgumentList '--db', $db, '--exit-after', '90' -PassThru
}

$note = Start-Process notepad.exe -PassThru
Wait 'Notepad to open' 15 { $note.Refresh(); $note.MainWindowHandle -ne 0 } | Out-Null
$n = $note.MainWindowHandle
$path = $note.MainModule.FileName
$title = "$($note.MainModule.FileVersionInfo.FileDescription.Trim()) is paused"
[W]::MoveWindow($n, 60, 40, 760, 560, $true) | Out-Null

# 45 of today's 60 seconds are used, so the cover is due in 15.
$db = Join-Path ([IO.Path]::GetTempPath()) "cover-$([guid]::NewGuid().ToString('N')).db"
dotnet $TestDll --timer $db $path 1 45
if ($LASTEXITCODE -ne 0) { throw 'No test data' }
$tracker = Start-Process (Join-Path $Programs 'Hearth.Tracker.exe') -ArgumentList '--db', $db, '--exit-after', '180' -PassThru
try {
  [W]::Front($n)
  $ms = Wait 'the cover' 30 { [W]::Find($title) -ne 0 }
  "The cover came up after {0:N1} s (15 were left)" -f ($ms / 1000)
  $cover = [W]::Find($title)
  $ms = Wait 'the cover to take the keyboard' 3 { [W]::GetForegroundWindow() -eq $cover }
  Start-Sleep -Milliseconds 600
  Shot '1-covered'
  $r = [W+R]::new()
  function Same { [W]::GetWindowRect($script:cover, [ref]$script:r) | Out-Null; "$($script:r)" -eq "$([W]::Bounds($script:n))" }
  if (-not (Same)) { throw "The cover is at $r, Notepad at $([W]::Bounds($n))" }
  "The cover sits exactly on Notepad: $r"
  Get-CimInstance Win32_Process -Filter "Name='Hearth.exe'" | ForEach-Object { "Memory of the cover: {0:N1} MB private" -f ($_.PrivatePageCount / 1MB) }

  [W]::MoveWindow($n, 200, 120, 640, 480, $true) | Out-Null
  $ms = Wait 'the cover to follow Notepad' 3 { Same }
  "It followed Notepad to a new place in $ms ms"

  # Another app stays usable, on top of both.
  $other = Start-Process charmap.exe -PassThru
  Wait 'Character Map to open' 15 { $other.Refresh(); $other.MainWindowHandle -ne 0 } | Out-Null
  $o = $other.MainWindowHandle
  [W]::MoveWindow($o, 420, 220, 480, 420, $true) | Out-Null
  [W]::Front($o)
  Wait 'the other app to be on top' 3 { $b = [W]::Bounds($o); [W]::GetForegroundWindow() -eq $o -and [W]::At($b.L + 40, $b.T + 60) -eq $o } | Out-Null
  Start-Sleep -Milliseconds 400
  if ([W]::GetForegroundWindow() -ne $o) { Shot 'failed'; throw 'The cover took the focus from another app' }
  if ([W]::At(230, 400) -ne $cover) { Shot 'failed'; throw 'Notepad is showing beside the other app' }
  Shot '2-other-app-on-top'
  'Another app works on top while Notepad stays covered'

  [W]::Front($n)
  Wait 'the cover to come forward with Notepad' 3 { [W]::GetForegroundWindow() -eq $cover } | Out-Null

  Click $cover 'OK'
  Wait 'OK to minimize Notepad' 3 { [W]::IsIconic($n) -and [W]::Find($title) -eq 0 } | Out-Null
  Start-Sleep -Milliseconds 400
  Shot '3-after-ok'
  'OK minimized Notepad and took the cover away'

  [W]::ShowWindow($n, 9) | Out-Null
  $ms = Wait 'the cover to come back' 5 { [W]::Find($title) -ne 0 }
  "Opening Notepad again covered it after $ms ms"
  $cover = [W]::Find($title)

  Click $cover 'Ignore limit'
  Start-Sleep -Milliseconds 500
  Shot '4-ignore-limit'
  Click $cover 'One more minute'
  Wait 'the cover to go' 3 { [W]::Find($title) -eq 0 -and [W]::GetForegroundWindow() -eq $n } | Out-Null
  $ms = Wait 'the minute to run out' 75 { [W]::Find($title) -ne 0 }
  "One more minute lasted {0:N0} s" -f ($ms / 1000)
  if ($ms -lt 50000) { throw 'That was less than a minute' }
  $cover = [W]::Find($title)

  Click $cover 'Close Notepad'
  Wait 'Notepad to close' 5 { $note.HasExited -and [W]::Find($title) -eq 0 } | Out-Null
  'Close closed Notepad'

  # A category's limit: 55 of its 60 seconds went to another app, so Notepad only gets the last few.
  Stop-Process $tracker -Force; $tracker.WaitForExit()
  $n = Open-Notepad
  Start-Tracker 'category' $path
  [W]::Front($n)
  Wait 'the category limit' 25 { [W]::Find($title) -ne 0 } | Out-Null
  $cover = [W]::Find($title)
  Says $cover "You've reached your limit on Productivity."
  Click $cover 'Ignore limit'
  Start-Sleep -Milliseconds 300
  Click $cover 'Ignore limit for today'
  Wait 'the cover to go' 3 { [W]::Find($title) -eq 0 } | Out-Null
  Start-Sleep -Seconds 3
  if ([W]::Find($title) -ne 0) { Shot 'failed'; throw 'The ignored category limit came back' }
  'A category limit counts other apps in the category, and can be ignored'

  # Downtime: Character Map is allowed, Notepad isn't.
  # First cover Notepad again, then stop the tracker: the cover goes and leaves Notepad as it was.
  Stop-Process $tracker -Force; $tracker.WaitForExit()
  Start-Tracker 'category' $path
  [W]::Front($n)
  Wait 'the category limit again' 25 { [W]::Find($title) -ne 0 } | Out-Null
  Stop-Process $tracker -Force; $tracker.WaitForExit()
  Wait 'the cover to go with the tracker' 5 { [W]::Find($title) -eq 0 } | Out-Null
  Start-Sleep -Milliseconds 500
  if ([W]::IsIconic($n)) { Shot 'failed'; throw 'Stopping the tracker minimized Notepad' }
  'Stopping the tracker takes the cover away and leaves the app open'
  $map = (Get-Process charmap)[0]
  Start-Tracker 'downtime' $map.MainModule.FileName
  [W]::Front($n)
  Wait 'downtime' 25 { [W]::Find($title) -ne 0 } | Out-Null
  $cover = [W]::Find($title)
  Says $cover 'Downtime'
  Start-Sleep -Milliseconds 500
  Shot '5-downtime'
  [W]::Front($map.MainWindowHandle)
  Start-Sleep -Seconds 3
  if ([W]::Find("$($map.MainModule.FileVersionInfo.FileDescription.Trim()) is paused") -ne 0) { Shot 'failed'; throw 'An allowed app was covered' }
  [W]::Front($n)
  Click $cover 'Ignore downtime'
  Start-Sleep -Milliseconds 300
  Click $cover 'Remind me in 15 minutes'
  Wait 'the cover to go' 3 { [W]::Find($title) -eq 0 } | Out-Null
  Start-Sleep -Seconds 3
  if ([W]::Find($title) -ne 0) { Shot 'failed'; throw 'Ignored downtime came back' }
  'Downtime covers Notepad, leaves the allowed app alone, and can be ignored'
  'The paused screen works'
}
finally {
  Get-Process charmap, notepad, Hearth, Hearth.Tracker -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}
