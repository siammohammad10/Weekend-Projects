# Store listing for the extension

The same text works for the Chrome Web Store and Microsoft Edge Add-ons. Upload `WindowsScreenTime-extension-<version>.zip` from the latest release.

## Name

Windows Screen Time

## Short description (132 characters at most)

Counts time on websites for the Windows Screen Time app on this PC, and pauses a site when its timer runs out.

## Description

Windows Screen Time shows how long you use each app on your PC, like Screen Time on an iPhone or Digital Wellbeing on Android. This extension adds websites: with it, time in Chrome or Edge is counted per site instead of as the browser, and you can give a site a daily timer or pause it during Focus mode.

It needs the Windows Screen Time app, which is free and open source: https://github.com/siammohammad10/Weekend-Projects/tree/main/windows-screen-time

How it works:
- The extension tells the app on this PC which site is in the active tab, as a site name like youtube.com. Never full addresses, page titles or what's on the page.
- When a site's timer runs out, or Focus mode pauses it, its tabs are covered with a page saying so. Once it's free again, the tab goes back to the site by itself.
- Everything stays on your PC. The extension talks only to the app, through the browser's native messaging, and sends nothing over the internet.

## Category

Productivity (Chrome: "Workflow & planning"; Edge: "Productivity")

## Single purpose (Chrome asks for this)

Report the active tab's site name to the Windows Screen Time app on the same PC, so it can count time per website and pause sites whose timer has run out.

## Permission justifications

- **tabs**: to read the active tab's address, turn it into a site name, and cover tabs on a paused site.
- **nativeMessaging**: to send the site name to the Windows Screen Time app on this PC and get back which sites are paused.
- **alarms**: to reconnect to the app every 30 seconds if the connection dropped.

Remote code: no. Host permissions: none.

## Data use (Chrome's privacy tab)

- Collects: "Web history" (only the site name of the active tab).
- It's used only for the app's purpose, isn't sold, isn't sent off the computer, isn't used for credit or lending, and isn't read by people.

## Privacy policy

https://siammohammad10.github.io/Weekend-Projects/windows-screen-time/privacy.html

## Images

- Icon: `extension/icons/128.png` (Chrome), `store/logo-300.png` (Edge's 300 × 300 logo)
- Screenshots (1280 × 800, real captures of the extension's paused page): `store/paused-timer.png`, `store/paused-focus.png`
- Small promo tile (440 × 280): `store/promo-440x280.png`
