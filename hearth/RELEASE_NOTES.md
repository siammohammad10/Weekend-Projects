A pre-release. It has been installed on one Windows PC so far, where it opens and counts apps; pausing apps, bedtime grayscale and the widget haven't been tried on a real PC yet. GitHub's Windows machine builds it, runs the tests, installs and removes both the installer and the package, and clicks through the dashboard; the website extension is tested end to end in Chromium.

New in 0.8.0:
- **It uses the whole screen.** Pages fill the window with two columns when there's room, and the chart and app list grow with it. The window opens filling the screen the first time and then remembers how you left it. F11 covers the taskbar too.
- **Smoother changes.** The sidebar highlight slides to the page you pick, pages fade and settle into place, Day and Week slide, switches glide and the bars grow in. If animation effects are off in Windows, nothing moves.
- **Proper buttons.** They were stretched into ovals; now they're rounded rectangles.
- Changing a setting no longer jumps back to the top of the page, and names like "SnippingTool.exe" show without the ".exe".

**Simplest install:** download `Hearth-0.8.0-Setup.exe` and run it. It installs over the old version and keeps your history. Windows may say "Windows protected your PC" because the app isn't signed by a known publisher yet: click **More info**, then **Run anyway**.

**With the widget and notification counts:** unzip `Hearth-0.8.0-msix.zip` and run `Install.ps1` with PowerShell. It asks once for administrator rights to trust the test certificate.

**Websites:** the extension (`Hearth-extension-0.8.0.zip` is the upload for the Chrome Web Store and Edge Add-ons). Until it's in the stores, add it with Developer mode; see "Counting websites" in the README.

Needs Windows 10 or 11, 64-bit; the widget needs Windows 11. Your usage stays in `%LOCALAPPDATA%\Hearth` and is never sent anywhere.
