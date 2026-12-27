A pre-release. It has been installed on one Windows PC so far, where it opens and counts apps; bedtime grayscale and the widget haven't been tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and removes both the installer and the package, clicks through the dashboard, and pauses a real Notepad window; the website extension is tested end to end in Chromium.

New in 0.9.1: **smoother, more like macOS and iOS.**
- Clicking a page in the sidebar used to draw an outline first and the highlight later. Now the row lights up at once, as on a Mac, and the page follows. The outline only shows when you use the Tab key.
- Switches stretch while you hold them, then slide across as the color comes in.
- Buttons give a little when pressed and spring back. Rows and buttons shade softly under the pointer.
- Days, limits and times fade to their new value instead of jumping.
- Flipping two switches quickly could undo the first one. Fixed.

New in 0.9.0: **app timers work like Screen Time on a Mac.**
- When an app's time is up, a "Time limit" cover sits on that app's own window and moves with it. The rest of the screen keeps working.
- **Ignore limit** gives you one more minute, 15 minutes, or the rest of the day.
- A notification tells you when 5 minutes are left.
- Limits can be as short as 1 minute.

Fixed:
- Pressing OK could leave a small window stub in the bottom left corner.
- OK and Close did nothing for Microsoft Store apps.
- While one app was paused, a second one wasn't.
- With the extension on, a timer on Chrome or Edge never ran out, because the time went to the websites. It now includes them.
- A timer was lost when an app like Discord updated itself into a new folder.
- Time spent looking at the paused screen was counted.
- Windows now tells Hearth the real size of each display, so it should stay sharp and in place when displays have different scaling (not tested with two displays yet).

**Simplest install:** download `Hearth-0.9.1-Setup.exe` and run it. It installs over the old version and keeps your history and timers. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

**With the widget and notification counts:** unzip `Hearth-0.9.1-msix.zip` and run `Install.ps1` with PowerShell. It asks once for administrator rights to trust the test certificate.

**Websites:** the extension (`Hearth-extension-0.9.1.zip` is the upload for the Chrome Web Store and Edge Add-ons). Until it's in the stores, add it with Developer mode; see "Counting websites" in the README.

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\Hearth` and is never sent anywhere.
