# Windows Screen Time

[![Windows build](https://github.com/siammohammad10/Weekend-Projects/actions/workflows/windows-screen-time.yml/badge.svg)](https://github.com/siammohammad10/Weekend-Projects/actions/workflows/windows-screen-time.yml)

Screen time for a Windows PC, like Digital Wellbeing on Android or Screen Time on an iPhone. It counts how long you actually use each app on this computer, shows it by day and week, and can pause an app once its daily time is up. Windows has nothing like this built in for your own use, so I made one.

Everything stays on the PC. Nothing is sent anywhere.

> **Status:** a pre-release, not tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and uninstalls it, runs the tracker and draws every page, and the website extension is tested end to end in Chromium (see [What's been checked](#whats-been-checked)). Counting on a real desktop, pausing apps and bedtime grayscale still need a first run on a real computer.

## What it does

| | |
| --- | --- |
| **Screen time** | Today's total, an hour-by-hour chart colored by category, and how it compares with your daily average. A week view with a bar per day and the average line. |
| **Most used** | Every app with its icon, category and time, biggest first. |
| **Unlocks** | How many times you came back to the PC: unlocking it, waking it, or the screen turning back on. |
| **App timers** | A daily limit for any app. When it runs out, the app is paused until midnight, like Android. |
| **Websites** | With the Chrome and Edge extension, sites count separately from the browser, and they can have timers too. |
| **Bedtime** | On a schedule, the whole screen turns gray. |
| **Focus mode** | Pick your distracting apps; while Focus mode is on, they're paused. Take a 5, 15 or 30 minute break whenever you need one. |
| **Light** | The tracker that's always running is one 1.7 MB program using about 4 MB of private memory. The dashboard only runs while its window is open. |

### What counts as screen time

Time counts for the app in front while the PC is unlocked and the screen is on. With no key press or mouse move for 5 minutes, it stops counting, unless a video is keeping the screen awake or the app is full screen (then it keeps counting for up to 3 hours with no input). Time while the PC sleeps, the screen is off or the PC is locked never counts. The desktop itself isn't an app, so it isn't counted.

## Getting it

1. Open the [latest release](https://github.com/siammohammad10/Weekend-Projects/releases?q=windows-screen-time) and download **WindowsScreenTime-…-Setup.exe**.
2. Run it. It installs for your account only, so there's no administrator prompt. Windows may say "Windows protected your PC" because the app isn't signed yet: click **More info**, then **Run anyway**.
3. Open **Windows Screen Time** from the Start menu. The tracker shows up as a blue ring icon by the clock (it may be under the ^ arrow) and starts with Windows from now on.

Time starts counting from then on, so the charts begin empty.

**Portable instead:** download the `-portable.zip`, unzip it into a folder that will stay put (not Downloads), and open `ScreenTime.exe`. It starts the tracker from that folder.

**To stop it:** right-click the tray icon and choose **Quit**. To keep it from starting with Windows, turn off **Start with Windows** in Settings.

**To remove it:** uninstall it from Settings → Apps. Your history stays in `%LOCALAPPDATA%\WindowsScreenTime` in case you reinstall; delete that folder to remove it too.

It needs Windows 10 or 11, 64-bit.

### Counting websites

Time in Chrome and Edge counts as the browser until you add the extension, which tells the app which site is in the active tab. Then sites show up next to your apps, and you can give them timers and add them to Focus mode.

1. In Chrome, go to `chrome://extensions` (in Edge, `edge://extensions`).
2. Turn on **Developer mode**.
3. Click **Load unpacked** and choose the `extension` folder. In the app, **Settings → Websites → Open the extension folder** opens it for you.

Settings then says "Counting websites in Chrome". When a site's timer runs out, or Focus mode pauses it, its tabs are covered with a "paused" page that goes back to the site by itself once it's free again. The extension only sends the site's name (like `youtube.com`, never the full address) to the app on this PC, and nothing goes anywhere else.

## Using it

- **Activity:** switch between **Day** and **Week** at the top, and use the arrows to look at earlier days. Hover over a bar to see that hour's breakdown. Click an app in Most used to give it a timer.
- **App timers:** click **Add a timer**, pick an app or website you've used this week, choose a limit, and save. When the time is up, a "paused" screen covers the app. **Close** asks the app to close (so it can save your work), and **OK** minimizes it. Opening it again brings the paused screen back until midnight.
- **Bedtime:** turn it on and set the start, end and days. The screen goes gray from the start time and comes back in the morning, or as soon as you turn bedtime off or quit the tracker.
- **Focus mode:** switch on the apps that distract you, then **Turn on now**.
- **Settings:** see whether websites are being counted, change an app's category if the guess is wrong, open the data folder, or delete your history.

Windows itself, File Explorer, Task Manager, Settings and this app are never paused, so you can always change a timer.

## How it works

![The tracker reads events from Windows and saves to a SQLite file; the dashboard reads that file and saves settings to it; the tracker opens the paused screen](docs/how-it-works.png)

There are two programs:

- **ScreenTime.Tracker.exe** runs all the time in the tray. Once a second it asks Windows which window is in front and which program owns it (for Store apps, it finds the real app inside ApplicationFrameHost), how long since the last input, and whether a program is keeping the display on. Windows tells it when the PC locks or unlocks and when the screen turns off or on. It adds the seconds up per app per minute and saves them to the database about every 30 seconds. It's written in C# and compiled ahead of time with Native AOT, with no packages, so it starts instantly and stays small.
- **ScreenTime.exe** is the dashboard, written in WPF with the Inter typeface. It reads the same database and saves your timers and settings there. The tracker notices the change within a few seconds. The tracker also starts this program, briefly, to show the "paused" screen.

Websites come from the extension in `extension/`. Chrome and Edge start `ScreenTime.Tracker.exe` as its [native messaging](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging) host, and the extension sends it the active tab's site every two seconds. That copy of the tracker saves it and answers with the sites that are paused right now. The running tracker, when Chrome or Edge is in front, counts the reported site instead of the browser. The tracker registers the host for both browsers each time it starts.

The database is one SQLite file at `%LOCALAPPDATA%\WindowsScreenTime\usage.db`. It uses the `winsqlite3.dll` that ships with Windows, so neither program carries a database library. A year of use is a few MB.

Bedtime's gray screen uses the Windows Magnification API's color effect, which only lasts while the tracker runs, so quitting it always brings the color back.

### Memory

Measured on GitHub's Windows machine (the windows-2025 image), not yet on a desktop:

| | Private memory | Working set |
| --- | --- | --- |
| Tracker, after 15 seconds | 4.2 MB | 15.2 MB |
| Dashboard, with its window open | 45.9 MB | 117.2 MB |

When you close the dashboard, it exits completely, and only the tracker is left. Task Manager's "Memory" column shows private memory.

## Files

```
windows-screen-time/
├── src/
│   ├── ScreenTime.Core/        counting rules, timers and schedules, the SQLite store
│   ├── ScreenTime.Tracker/     the tray program: Win32 calls, the tray icon, bedtime grayscale
│   └── ScreenTime.App/         the dashboard and the paused screen (WPF, Inter font)
├── extension/                  the Chrome and Edge extension (Manifest V3) and its "paused" page
├── installer/                  the Inno Setup script for Setup.exe
├── tests/ScreenTime.Tests/     tests for the core, plus made-up data for drawing the pages in CI
├── tests/extension/            the extension's end-to-end test in Chromium
├── assets/                     the app icon
├── docs/                       the diagram in this README
└── Directory.Build.props       settings shared by every project
```

## Building and tests

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). On Windows:

```
dotnet run --project tests/ScreenTime.Tests
dotnet publish src/ScreenTime.Tracker -c Release -r win-x64 -o out
dotnet publish src/ScreenTime.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out
```

The tracker's publish needs Visual Studio's "Desktop development with C++" tools for Native AOT. The tests also run on Linux and macOS (they use the system's SQLite), because the core has no Windows code.

The extension test runs Chromium with the extension and the test program as its host:

```
dotnet build tests/ScreenTime.Tests -c Release
npm install --no-save playwright
npx playwright install chromium
node tests/extension/e2e.mjs
```

Releases: bump `VERSION` and update `RELEASE_NOTES.md` on main, and the workflow publishes a pre-release with the installer and the portable zip.

The [GitHub workflow](../.github/workflows/windows-screen-time.yml) does all of this on every change. It also runs the tracker for 25 seconds, talks to it the way Chrome does, measures both programs' memory, draws each page from made-up test data, builds the installer, installs and uninstalls it, and runs the extension test.

## What's been checked

Checked on GitHub's Windows machine, on every change:

- 28 tests of the counting rules (idle time, sleep gaps, locking, video, minute boundaries, unlocks), timers, Focus mode, bedtime windows across midnight, daylight saving days, site names, the browser host's messages, and the database.
- The tracker builds with Native AOT (1.7 MB), runs, creates its database, registers the browser host, answers a message the way Chrome sends it, and quits when asked.
- The dashboard draws every page, in light and dark.
- Setup.exe installs without an administrator prompt, starts the tracker and sets it to start with Windows; the uninstaller removes the app and the startup entry.
- In Chromium on Linux, with the real extension and the same host code: the active site reaches the database, a used-up timer covers the tab (and new tabs on that site), removing the timer brings the site back, Focus mode covers it, and a break lets it through.

Not checked yet, because it needs a real desktop with a person using it: that the counts match real use, the tray icon and menu, the paused screen appearing over a real app, closing and minimizing apps from it, bedtime grayscale, starting with Windows after a restart, and the extension in real Chrome and Edge on Windows.

## What's next

- A Windows 11 widget for the Widgets board (Win + W), showing today's time and top apps. Widgets only work for apps installed as a signed package (MSIX), so this comes with a proper installer.
- The extension in the Chrome Web Store and Edge Add-ons, so it installs with one click instead of Developer mode.
- How many notifications each app sends, which also needs the app to be packaged.
- An installer, and signing so Windows stops warning about it.

Do Not Disturb at bedtime isn't planned: Windows has no public way for an app to turn it on.

## Credits

[Inter](https://rsms.me/inter/) by Rasmus Andersson, under the SIL Open Font License (`src/ScreenTime.App/Fonts/OFL.txt`).

## Author

Mohammad Siam, Electrical Engineering, Texas Tech University.

## License

MIT. See [LICENSE](LICENSE).
