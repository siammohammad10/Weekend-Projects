A pre-release. It has been installed on one Windows PC so far. GitHub's Windows machine builds it and now tests it much harder: it checks the times, pauses real apps, crosses midnight, updates from older versions with everything running, and makes over 1,700 random clicks. Store apps, games, two displays, and sleep and lock still need trying on a real PC.

Fixed in 0.10.1:
- Opening Hearth didn't start the tracker if it wasn't running, so nothing was counted until the next sign-in.
- Turning **Start with Windows** off and on again in Settings saved a path that doesn't exist, so Hearth wouldn't start with Windows. Starting the tracker repairs it.
- Updating turned **Start with Windows** back on for people who had turned it off.
- Updating could fail if a browser with the extension was open.
- If the history file was busy, up to 30 seconds of counting were lost. They're now saved a moment later.
- A damaged history file stopped Hearth from starting. It's now kept to one side and a new one is started.
- The dashboard held on to memory after a lot of clicking. It now gives it back when you stop.
- Left open past midnight, "Today" kept showing yesterday.
- After a change of time zone, days were still split by the old one until a restart.
- You could set a timer on File Explorer that did nothing. It now says that Windows itself is never paused.
- Chart hours follow a 24-hour clock if your PC uses one.

New in 0.10.0:
- **Category limits.** One daily limit for all your games, or all your social apps and sites, together.
- **Limits by day.** For example, 1 hour on weekdays and 3 on weekends, or no limit on Sunday.
- **Downtime.** During the hours you set, only the apps you allow work. You get a notification 5 minutes before it starts, and you can let an app through for a while.
- **Weekly report.** Last week next to the week before: your daily average, longest day, most used apps and what changed the most. It's in Activity, and a notification tells you when a new one is ready. You can turn that off in Settings.
- The page that covers a paused website now has **Ignore limit** too.

Fixed: quitting Hearth from the tray while an app was covered minimized that app.

**Simplest install:** download `Hearth-0.10.1-Setup.exe` and run it. It installs over the old version and keeps your history and timers. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

**With the widget and notification counts:** unzip `Hearth-0.10.1-msix.zip` and run `Install.ps1` with PowerShell. It asks once for administrator rights to trust the test certificate.

**Websites:** the extension (`Hearth-extension-0.10.1.zip` is the upload for the Chrome Web Store and Edge Add-ons). Until it's in the stores, add it with Developer mode; see "Counting websites" in the README. If you already added it, click its reload button on the extensions page to get the new version.

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\Hearth` and is never sent anywhere.
