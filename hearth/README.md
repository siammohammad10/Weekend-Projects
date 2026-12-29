# Hearth

[![Windows build](https://github.com/siammohammad10/Weekend-Projects/actions/workflows/hearth.yml/badge.svg)](https://github.com/siammohammad10/Weekend-Projects/actions/workflows/hearth.yml)

Screen time for a Windows PC, like Digital Wellbeing on Android or Screen Time on an iPhone. It counts how long you actually use each app on this computer, shows it by day and week, and can pause an app once its daily time is up. Windows has nothing like this built in for your own use, so I made one.

https://github.com/user-attachments/assets/a8a4812e-415f-453c-8c6b-8506056805eb

**[Get it from the Microsoft Store](https://apps.microsoft.com/detail/9N9QS997S4RQ)**, where it's called Hearth Screen Time, or [download it here](#getting-it).

Everything stays on the PC. Nothing is sent anywhere.

## What it does

| | |
| --- | --- |
| **Screen time** | Today's total, an hour-by-hour chart colored by category, and how it compares with your daily average. A week view with a bar per day and the average line. |
| **Most used** | Every app with its icon, category and time, biggest first. |
| **Unlocks** | How many times you came back to the PC: turning it on and signing in, unlocking it, waking it, or the screen turning back on. |
| **Weekly report** | Last week next to the week before: your daily average, longest day, most used apps and what changed the most. A notification tells you when a new one is ready. |
| **App timers** | A daily limit for any app or website, or for a whole category such as Games. It can be the same every day or different by day. Five minutes before it runs out you get a notification; then the app's window is covered until midnight, with **Ignore limit** if you need more time, like Screen Time on a Mac. You can pick any installed app or game, even one you haven't used yet. |
| **Websites** | With the Chrome and Edge extension, sites count separately from the browser, and they can have timers too. |
| **Downtime** | On a schedule, only the apps you allow work and everything else is paused. |
| **Bedtime** | On a schedule, the whole screen turns gray. |
| **Focus mode** | Pick your distracting apps; while Focus mode is on, they're paused. Take a 5, 15 or 30 minute break whenever you need one. |
| **Widget** | A Windows 11 widget (Win + W) in small, medium and large, with today's time, top apps and timers running low. Package version only. |
| **Notifications** | How many notifications each app sent, after you allow it. Package version only. |
| **Light** | The tracker that's always running is one 3.1 MB program using about 5 MB of private memory. The dashboard only runs while its window is open. |

### What counts as screen time

Time counts for the app in front while the PC is unlocked and the screen is on. With no key press or mouse move for 5 minutes, it stops counting, unless a video is keeping the screen awake or the app is full screen (then it keeps counting for up to 3 hours with no input). Time while the PC sleeps, the screen is off or the PC is locked never counts. The desktop itself isn't an app, so it isn't counted.

## Getting it

**Microsoft Store (simplest)**

Get **[Hearth Screen Time](https://apps.microsoft.com/detail/9N9QS997S4RQ)** from the Microsoft Store. It installs without any warnings, has the widget and notification counts, and the Store keeps it up to date. It counts apps but not websites, because the Store didn't approve the permission browsers need to reach the app.

If you had another version of Hearth, uninstall it first. The Store version copies its history the first time it opens. After that it keeps its own, and uninstalling it deletes that copy.

**From GitHub, with websites**

There are two ways to install this one, from the [latest release](https://github.com/siammohammad10/Weekend-Projects/releases?q=hearth). Pick one.

**Setup.exe**

1. Download **Hearth-…-Setup.exe** and run it. It installs for your account only, so there's no administrator prompt. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.
2. Open **Hearth** from the Start menu. The tracker shows up as a blue ring icon by the clock (it may be under the ^ arrow) and starts with Windows from now on.

**The package, with the widget and notification counts**

Windows only lets packaged apps add widgets and read notifications, so these two need this version.

1. Download **Hearth-…-msix.zip** and unzip it.
2. Right-click **Install.ps1** and choose **Run with PowerShell**. It asks for administrator rights once, to trust the certificate the package is signed with, then installs the package and the Windows App SDK runtime it needs.
3. Open **Hearth** from the Start menu.
4. For the widget, press **Win + W**, click **+** (Add widgets), and pick **Hearth**.
5. For notification counts, open **Activity** and click **Allow** under Notifications.

Until the package is signed with a certificate Windows already trusts (see [What's next](#whats-next)), each release is signed with its own test certificate, so Install.ps1 asks to trust it again when you update. If you had the Setup.exe version, uninstall it first; both versions share the same history.

Either way, time starts counting from then on, so the charts begin empty.

**Portable instead:** download the `-portable.zip`, unzip it into a folder that will stay put (not Downloads), and open `Hearth.exe`. It starts the tracker from that folder.

**To stop it:** right-click the tray icon and choose **Quit**. To keep it from starting with Windows, turn off **Start with Windows** in Settings (in the package version, use Windows Settings → Apps → Startup).

**To remove it:** uninstall it from Windows Settings → Apps. With the versions from GitHub, your history stays in `%LOCALAPPDATA%\Hearth` in case you reinstall; delete that folder to remove it too.

It needs Windows 10 or 11, 64-bit. The widget needs Windows 11.

### Counting websites

This works with the versions from GitHub, not the one from the Microsoft Store. Time in Chrome and Edge counts as the browser until the extension is on, which tells the app which site is in the active tab. Then sites show up next to your apps, and you can give them timers and add them to Focus mode.

**Once the extension is in the Chrome Web Store and Edge Add-ons** (it's on its way), the app adds it for you: after installing, the next time you open Chrome or Edge it asks whether to turn on "Hearth". Click **Enable** and that's it. Setup.exe can also add it for everyone on the PC, which asks for administrator permission once. Windows doesn't let any app turn a browser extension on without asking you.

**Until then**, add it by hand:

1. In Chrome, go to `chrome://extensions` (in Edge, `edge://extensions`).
2. Turn on **Developer mode**.
3. Click **Load unpacked** and choose the `extension` folder. In the app, **Settings → Websites → Open the extension folder** opens it for you.

Settings then says "Counting websites in Chrome". When a site's timer runs out, or Focus mode pauses it, its tabs are covered with a "paused" page that goes back to the site by itself once it's free again. The extension only sends the site's name (like `youtube.com`, never the full address) to the app on this PC, and nothing goes anywhere else.

## Using it

- **Activity:** switch between **Day**, **Week** and **Report** at the top, and use the arrows to look further back. Hover over a bar to see that hour's breakdown. Click an app in Most used to give it a timer.
- **App timers:** pick an app or website you've used this week under **Add a timer**, choose a limit, and save. When the time is up, a "Time limit" cover sits on that app's window and moves with it, and everything else on the screen keeps working. **OK** minimizes the app, and **Close** asks it to close (so it can save your work). **Ignore limit** gives you one more minute, 15 minutes, or the rest of the day. Opening the app again brings the cover back until midnight. A timer on Chrome or Edge includes the websites open in it. Under **Categories**, one limit covers everything in a category together; ignoring it lets the whole category through. **By day** sets a different limit for each day; going past 23 hours means no limit that day. If an app has its own limit and its category has one too, whichever runs out first pauses it. Sound isn't muted, so close or pause a video yourself.
- **Downtime:** turn it on, set the hours and days, and switch on the apps that should keep working. A notification comes 5 minutes before it starts. **Ignore downtime** on the cover lets one app through for a minute, 15 minutes, or until it ends. Websites follow their browser: allow Chrome and its sites work too.
- **Bedtime:** turn it on and set the start, end and days. The screen goes gray from the start time and comes back in the morning, or as soon as you turn bedtime off or quit the tracker.
- **Focus mode:** switch on the apps that distract you, then **Turn on now**.
- **Widget:** in the package version, add it from the Widgets board (Win + W). Small shows today's total; medium adds your top three apps; large adds unlocks and any timer with less than 15 minutes left. Clicking it opens the dashboard.
- **Notifications:** in the package version, Activity shows how many notifications each app sent that day, once you click **Allow**. The app counts them; it never reads or stores what they say.
- **Window:** it opens filling the screen the first time, then however you left it. **F11** covers the taskbar too, and F11 or Esc goes back. Ctrl+1 to Ctrl+6 jump between pages. If you turn off animation effects in Windows, the pages change without moving.
- **Settings:** turn the weekly report's notification off, see whether websites are being counted, change an app's category if the guess is wrong, open the data folder, or delete your history.

Windows itself and its password and permission prompts, File Explorer, Task Manager, Settings and this app are never paused, so you can always change a timer.

## How it works

![The tracker reads events from Windows and saves to a SQLite file; the dashboard reads that file and saves settings to it; the tracker opens the paused screen](docs/how-it-works.png)

There are two programs:

- **Hearth.Tracker.exe** runs all the time in the tray. Once a second it asks Windows which window is in front and which program owns it (for Store apps, it finds the real app inside ApplicationFrameHost), how long since the last input, and whether a program is keeping the display on. Windows tells it when the PC locks or unlocks and when the screen turns off or on. It adds the seconds up per app per minute and saves them to the database about every 30 seconds. It's written in C# and compiled ahead of time with Native AOT, with no packages, so it starts instantly and stays small.
- **Hearth.exe** is the dashboard, written in WPF with the Inter typeface. It reads the same database and saves your timers and settings there. The tracker notices the change within a few seconds. The tracker also starts this program about 12 seconds before an app's time is up, to cover that app's windows. That copy uses about 31 MB, closes two minutes after the app is out of sight, and isn't running at all when nothing is paused.

Websites come from the extension in `extension/`. Chrome and Edge start `Hearth.Tracker.exe` as its [native messaging](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging) host, and the extension sends it the active tab's site every two seconds. That copy of the tracker saves it and answers with the sites that are paused right now. The running tracker, when Chrome or Edge is in front, counts the reported site instead of the browser. The tracker registers the host for both browsers each time it starts. Once `extension/store.json` has the extension's store IDs, the tracker and the installer also add each browser's "external extension" entry, which points the browser at the store listing; the browser then asks once before turning it on.

The database is one SQLite file at `%LOCALAPPDATA%\Hearth\usage.db`. It uses the `winsqlite3.dll` that ships with Windows, so neither program carries a database library. A year of use is a few MB.

In the package version, Windows starts the tracker through the package's startup task. The widget is served by `Hearth.exe --widgets`, which Windows starts through COM when the Widgets board needs it; it builds the widget's Adaptive Card from the same database every minute while the widget is on screen. The tracker reads the notification center every 10 seconds through `UserNotificationListener` and saves each new notification's app and time. The package turns off Windows' file and registry redirection for packaged apps, so it shares its history and the browser setup with the Setup.exe version.

Bedtime's gray screen uses the Windows Magnification API's color effect, which only lasts while the tracker runs, so quitting it always brings the color back.

### Memory

Measured on GitHub's Windows machine (the windows-2025 image), not yet on a desktop:

| | Private memory | Working set |
| --- | --- | --- |
| Tracker, after 15 seconds | 4.7 MB | 16.4 MB |
| Dashboard, with its window open | 48.6 MB | 118.6 MB |

When you close the dashboard, it exits completely, and only the tracker is left. Task Manager's "Memory" column shows private memory.

## Files

```
hearth/
├── src/
│   ├── Hearth.Core/        counting rules, timers and schedules, the SQLite store, the browser host, the widget's cards
│   ├── Hearth.Tracker/     the tray program: Win32 calls, the tray icon, bedtime grayscale, notification counts
│   └── Hearth.App/         the dashboard, the paused screen and the widget provider (WPF, Inter font)
├── extension/                  the Chrome and Edge extension (Manifest V3), its "paused" page, and store.json with its store IDs
├── store/                      what the store listings need: the text, the screenshots and the promo tile
├── privacy.html                the privacy policy the listings link to
├── installer/                  the Inno Setup script for Setup.exe
├── packaging/                  the .msix manifest, its icons, and the scripts that build and install it
├── tests/Hearth.Tests/     tests for the core, plus made-up data for drawing the pages in CI
├── tests/cover/                runs a real timer against Notepad and checks the cover
├── tests/system/               checks the real programs on a desktop: times, midnight, updates, random clicks
├── tests/extension/            the extension's end-to-end test in Chromium
├── assets/                     the app icon
├── video.html                  the page that plays the video
├── docs/                       the video and the diagram in this README
└── Directory.Build.props       settings shared by every project
```

## Building and tests

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). On Windows:

```
dotnet run --project tests/Hearth.Tests
dotnet publish src/Hearth.Tracker -c Release -r win-x64 -o out
dotnet publish src/Hearth.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out
```

The tracker's publish needs Visual Studio's "Desktop development with C++" tools for Native AOT. The tests also run on Linux and macOS (they use the system's SQLite), because the core has no Windows code.

The extension test runs Chromium with the extension and the test program as its host:

```
dotnet build tests/Hearth.Tests -c Release
npm install --no-save playwright
npx playwright install chromium
node tests/extension/e2e.mjs
```

The package is built by `packaging/build-msix.ps1` from the published programs, with the Windows SDK's makeappx and signtool, and signed with the certificate you give it. With `-Store` it builds the unsigned package for the Microsoft Store, with the identity the Store gave the app; the text and answers for that listing are in `store/microsoft-store.md`.

Publishing the extension: upload `Hearth-extension-<version>.zip` from a release to the [Chrome Web Store](https://chrome.google.com/webstore/devconsole) and [Edge Add-ons](https://partner.microsoft.com/dashboard/microsoftedge), with the text and images in `store/`. When each listing is live, put its ID in `extension/store.json` and bump `VERSION`; from that release on, installing the app offers the extension to the browser.

Releases: bump `VERSION` and update `RELEASE_NOTES.md` on main, and the workflow publishes a release with the installer, the portable zip and the package.

The [GitHub workflow](../.github/workflows/hearth.yml) does all of this on every change. It also runs the tracker for 25 seconds, talks to it the way Chrome does, measures both programs' memory, draws each page from made-up test data, builds the installer and the package, installs and uninstalls both (once with made-up store IDs, to check the browser entries are added and removed), builds the extension's store upload, and runs the extension test.

## What's been checked

Checked on GitHub's Windows machine, on every change:

- 49 tests of the counting rules (idle time, sleep gaps, locking, video, minute boundaries, unlocks, signing in), timers, finding installed games, category limits, limits by day, downtime, the weekly report, Focus mode, bedtime windows across midnight, daylight saving days, site names, the browser host's messages, the store IDs, notification counts, the widget's cards, the database, and updating from older versions.
- The tracker builds with Native AOT (1.7 MB), runs, creates its database, registers the browser host, answers a message the way Chrome sends it, and quits when asked.
- The dashboard draws every page, in light and dark, in a small window and a 1920-wide one. The real window is also clicked through, including faster than the pages can move, with real mouse clicks too, to check that every transition finishes.
- A timer on a real Notepad window: the cover comes up when the time is up, sits exactly on the window, follows it when it moves, takes the keyboard, and lets another app sit on top. OK, Close, Ignore limit and One more minute do what they say, and opening Notepad again covers it at once. A category limit counts time from another app in it, downtime covers Notepad but not an app that's allowed, and stopping the tracker takes the cover away and leaves Notepad open.
- On a real desktop: the times come out within a second or two of what they should be, the tracker's memory and handles stay flat while switching apps, Focus mode covers two apps at once, a used-up timer ends at midnight, bedtime turns the screen gray and quitting brings the color back, Windows receives the 5-minute, downtime and weekly report notifications, clicking them opens the right page, and a damaged history file is set aside instead of stopping the app.
- A stand-in for a Steam game that has never been played: it's found, searched for, given a timer by clicking through the dashboard, and covered when its time is up, also when a different program in its folder is running. Epic, Riot and the other stores are only tested with sample files, and Hearth hasn't been tried with a real game yet.
- Signing in counts as one unlock, however often the tracker starts.
- Over 1,700 random clicks through the dashboard, with a normal history, none, and over a year of heavy use, and in English, Bangla, German and Arabic.
- Updating from 0.7.0 and 0.10.0 with the dashboard, the tracker and a browser running keeps the history, timers and settings.
- The real extension in Chromium on Windows, with the real tracker: the site is counted and then covered.
- Setup.exe installs without an administrator prompt, starts the tracker and sets it to start with Windows; the uninstaller removes the app and the startup entry.
- The package installs with the Windows App SDK runtime, Windows starts its widget provider through COM, and the packaged tracker answers through its alias the way Chrome would start it. Then it's removed.
- In Chromium on Linux, with the real extension and the same host code: the active site reaches the database, a used-up timer covers the tab (and new tabs on that site), removing the timer brings the site back, a category limit covers it and can be ignored from the page, Focus mode covers it, and a break lets it through.

Not checked yet, because it needs a real desktop with a person using it: that the counts match a full day of real use, the tray menu, locking and sleep, the cover over Store apps, games and more than one display, starting with Windows after a restart, how the notifications look, the extension in Chrome and Edge themselves, the widget on the Widgets board (GitHub's Windows machine is Windows Server, which has no Widgets board), and notification counting.

## What's next

- Signing the package with a certificate Windows already trusts, so it installs with a double-click. The Microsoft Store version already is; this one needs a code-signing certificate.
- The extension in the Chrome Web Store and Edge Add-ons, so installing the app offers it to the browser and it takes one click to turn on. Everything for the listings is ready in `store/`.

Do Not Disturb at bedtime isn't planned: Windows has no public way for an app to turn it on.

## Credits

The widget uses the [Windows App SDK](https://github.com/microsoft/WindowsAppSDK). [Inter](https://rsms.me/inter/) by Rasmus Andersson, under the SIL Open Font License (`src/Hearth.App/Fonts/OFL.txt`).

The music in the video is [Lofi Jam](https://freemusicarchive.org/music/John_Bartmann/moody-beats/lofi-jam/) by John Bartmann (CC0). The voice is computer generated, with [Kokoro](https://github.com/hexgrad/kokoro).

## Author

Mohammad Siam, Electrical Engineering, Texas Tech University.

## License

MIT. See [LICENSE](LICENSE).
