A pre-release: it hasn't been tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and removes both the installer and the package, and checks the tracker and the widget provider start; the website extension is tested end to end in Chromium.

New in 0.4.0: **a Windows 11 widget and notification counts**, in a new package version (the `-msix.zip`). Unzip it and run `Install.ps1` with PowerShell; it asks once for administrator rights to trust the test certificate. Then add the widget from the Widgets board (Win + W), and click **Allow** under Notifications in the app.

**Simplest install:** download `WindowsScreenTime-0.4.0-Setup.exe` and run it (no widget or notification counts in this version). It installs for your account only. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

What's in it:
- Screen time by day and week, time per app and site, unlocks
- App and website timers that pause until midnight
- Bedtime grayscale and Focus mode
- A widget and notification counts (package version)
- The tracker in the tray uses about 5 MB of private memory

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\WindowsScreenTime` and is never sent anywhere.
