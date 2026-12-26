A pre-release: it hasn't been tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and uninstalls it, and checks the tracker; the website extension is tested end to end in Chromium.

New in 0.3.0: **websites**. Add the extension in Chrome or Edge, and sites count separately from the browser, with their own timers and Focus mode. When a site is paused, its tabs are covered until it's free again. See "Counting websites" in the README for the three steps.

**Download** `WindowsScreenTime-0.3.0-Setup.exe` and run it. It installs for your account only, with no administrator prompt. Windows may say "Windows protected your PC" because the app isn't signed yet: click **More info**, then **Run anyway**. Or take the portable zip, unzip it into a folder that will stay put, and open `ScreenTime.exe`.

What's in it:
- Screen time by day and week, time per app and site, unlocks
- App and website timers that pause until midnight
- Bedtime grayscale and Focus mode
- The tracker in the tray uses about 4 MB of private memory

Needs Windows 10 or 11, 64-bit. Your usage stays in `%LOCALAPPDATA%\WindowsScreenTime` and is never sent anywhere.
