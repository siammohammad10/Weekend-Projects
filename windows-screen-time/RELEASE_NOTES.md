A pre-release: it hasn't been tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and removes both the installer and the package, and checks the tracker and the widget provider start.

New in 0.5.0: **the browser extension is gone.** Time in a browser counts as that browser again, not per website. Updating removes what 0.3 and 0.4 set up for it, along with any website timers; the time already counted stays in your history.

**Simplest install:** download `WindowsScreenTime-0.5.0-Setup.exe` and run it. It installs for your account only. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

**With the widget and notification counts:** unzip `WindowsScreenTime-0.5.0-msix.zip` and run `Install.ps1` with PowerShell. It asks once for administrator rights to trust the test certificate. Then add the widget from the Widgets board (Win + W), and click **Allow** under Notifications in the app.

What's in it:
- Screen time by day and week, time per app, unlocks
- App timers that pause an app until midnight
- Bedtime grayscale and Focus mode
- A Windows 11 widget and notification counts (package version)
- The tracker in the tray uses about 5 MB of private memory

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\WindowsScreenTime` and is never sent anywhere.
