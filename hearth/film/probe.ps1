Add-Type @'
using System; using System.Runtime.InteropServices;
public static class P {
  public struct R { public int L, T, Rt, B; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string t);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool r);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern uint SendInput(uint n, byte[] i, int s);
  [DllImport("user32.dll")] public static extern bool SystemParametersInfoW(uint a, uint b, IntPtr c, uint d);
  public static void Front(IntPtr h) { SendInput(1, new byte[40], 40); SetForegroundWindow(h); }
}
'@
Add-Type -AssemblyName System.Drawing
$dll = 'tests/Hearth.Tests/bin/Release/net10.0/Hearth.Tests.dll'
$env:HEARTH_FILM_SCALE = $null
New-Item -ItemType Directory -Force film-out | Out-Null
function Probe($label, $target, $anim, $try) {
  [P]::SystemParametersInfoW(0x1043, 0, [IntPtr]$anim, 0) | Out-Null
  $env:HEARTH_COVER_TRY = $try
  $p = if ($target -eq 'snake') { Start-Process C:\Games\Snake\Snake.exe -ArgumentList '40 40 1100 800' -PassThru } else { Start-Process notepad.exe -PassThru }
  for ($i = 0; $i -lt 100 -and $p.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 100; $p.Refresh() }
  $h = $p.MainWindowHandle
  if ($target -ne 'snake') { [P]::MoveWindow($h, 40, 40, 1100, 800, $true) | Out-Null }
  $title = "$($p.MainModule.FileVersionInfo.FileDescription.Trim()) is paused"
  $db = Join-Path $env:RUNNER_TEMP "probe-$label.db"
  dotnet $dll --timer $db $p.MainModule.FileName 1 52 | Out-Null
  $t = Start-Process out/Hearth.Tracker.exe -ArgumentList '--db', $db, '--exit-after', '40' -PassThru
  [P]::Front($h)
  $c = [IntPtr]::Zero
  for ($i = 0; $i -lt 300 -and $c -eq 0; $i++) { Start-Sleep -Milliseconds 100; $c = [P]::FindWindowW([NullString]::Value, $title) }
  Start-Sleep -Seconds 2
  $r = New-Object P+R; [P]::GetWindowRect($c, [ref]$r) | Out-Null
  $b = [Drawing.Bitmap]::new(1920, 1080); [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size)
  $ok = 0; $n = 0
  for ($x = $r.L + 20; $x -lt $r.Rt - 20; $x += 40) { foreach ($y in ($r.T + 20), ($r.T + 60), ($r.B - 60), ($r.B - 20)) { $q = $b.GetPixel($x, $y); $n++; if ([math]::Abs($q.R - 242) -lt 4 -and [math]::Abs($q.B - 247) -lt 4) { $ok++ } } }
  "PROBE $label target=$target animations=$anim try=$try cover=$($r.L),$($r.T)..$($r.Rt),$($r.B) covered $ok of $n edge points"
  $s = [Drawing.Bitmap]::new($b, 640, 360); $s.Save((Join-Path (Resolve-Path film-out) "probe-$label.png"))
  Stop-Process -Id $p.Id -Force; Start-Process out/Hearth.Tracker.exe -ArgumentList '--quit' -Wait; Start-Sleep 2
  Get-Process Hearth, Hearth.Tracker -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
}
Probe 1 notepad 0 ''
Probe 2 notepad 1 ''
Probe 3 snake 0 ''
Probe 4 snake 1 ''
Probe 5 snake 1 'a'
Probe 6 snake 1 'c'
