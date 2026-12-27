A pre-release. It has been installed on one Windows PC so far. GitHub's Windows machine builds it, runs the tests, installs and removes both the installer and the package, clicks through the dashboard, and pauses a real Notepad window with a timer, a category limit and downtime; the website extension is tested end to end in Chromium. Bedtime grayscale, the notifications and the widget haven't been confirmed on a real PC yet.

New in 0.10.0:
- **Category limits.** One daily limit for all your games, or all your social apps and sites, together.
- **Limits by day.** For example, 1 hour on weekdays and 3 on weekends, or no limit on Sunday.
- **Downtime.** During the hours you set, only the apps you allow work. You get a notification 5 minutes before it starts, and you can let an app through for a while.
- **Weekly report.** Last week next to the week before: your daily average, longest day, most used apps and what changed the most. It's in Activity, and a notification tells you when a new one is ready. You can turn that off in Settings.
- The page that covers a paused website now has **Ignore limit** too.

Fixed: quitting Hearth from the tray while an app was covered minimized that app.

**Simplest install:** download `Hearth-0.10.0-Setup.exe` and run it. It installs over the old version and keeps your history and timers. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

**With the widget and notification counts:** unzip `Hearth-0.10.0-msix.zip` and run `Install.ps1` with PowerShell. It asks once for administrator rights to trust the test certificate.

**Websites:** the extension (`Hearth-extension-0.10.0.zip` is the upload for the Chrome Web Store and Edge Add-ons). Until it's in the stores, add it with Developer mode; see "Counting websites" in the README. If you already added it, click its reload button on the extensions page to get the new version.

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\Hearth` and is never sent anywhere.
