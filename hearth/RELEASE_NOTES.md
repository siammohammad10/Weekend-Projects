A pre-release: it hasn't been tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and removes both the installer and the package, and checks the tracker and the widget provider start; the website extension is tested end to end in Chromium.

New in 0.7.0: **a new name, Hearth.** It used to be called Windows Screen Time. Installing this version moves your history over, replaces the old app and its startup entry, and the programs are now `Hearth.exe` and `Hearth.Tracker.exe`. If you had the old package (the .msix) installed, `Install.ps1` removes it.

**Simplest install:** download `Hearth-0.7.0-Setup.exe` and run it. It installs for your account only. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

**With the widget and notification counts:** unzip `Hearth-0.7.0-msix.zip` and run `Install.ps1` with PowerShell. It asks once for administrator rights to trust the test certificate.

**Websites:** the extension (`Hearth-extension-0.7.0.zip` is the upload for the Chrome Web Store and Edge Add-ons). Until it's in the stores, add it with Developer mode; see "Counting websites" in the README.

What's in it:
- Screen time by day and week, time per app and website, unlocks
- App and website timers that pause until midnight
- Bedtime grayscale and Focus mode
- A Windows 11 widget and notification counts (package version)
- The tracker in the tray uses about 5 MB of private memory

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\Hearth` and is never sent anywhere.
