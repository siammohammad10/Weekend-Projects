# Microsoft Store listing

What to put in each section in [Partner Center](https://partner.microsoft.com/dashboard/apps-and-games/overview) → Hearth Screen Time. The package is in the `hearth-store` artifact of the Hearth workflow run.

## Pricing and availability

- Markets: all
- Audience: public
- Base price: Free
- Free trial: none

## Properties

- Category: Productivity
- Does it access, collect or transmit personal information: Yes
- Privacy policy: https://siammohammad10.github.io/Weekend-Projects/hearth/privacy.html
- Website: https://siammohammad10.github.io/Weekend-Projects/hearth/video.html
- Support: https://github.com/siammohammad10/Weekend-Projects/issues

## Age ratings

A utility, not a game. No violence, sexual content, gambling, drugs or bad language, no purchases, no chat or sharing between users, no location, and it doesn't open the web.

## Store listing (English, United States)

### Description

Hearth shows how you spend time on your PC, like Screen Time on an iPhone or Digital Wellbeing on Android.

It counts how long each app is in front while you're using the computer, and shows it by day and by week. If an app takes more of your day than you want, give it a daily limit. When the time is up, Hearth covers that app's window, and the rest of your PC keeps working.

What you can do:
• See today's total, an hour-by-hour chart and your most used apps
• Set a daily limit for one app, or for a whole category like games
• Choose different limits for weekdays and weekends
• Turn on Downtime, so only the apps you allow work during the hours you pick
• Use Focus mode to pause the apps that distract you
• Turn the screen gray at bedtime
• Read a short report each week
• Put today's screen time on the Windows 11 widgets board

Everything stays on your PC. There's no account, no ads and no analytics, and nothing is sent anywhere.

Counting websites needs a small browser extension for Chrome or Edge. Settings in the app shows how to add it.

Hearth is free and open source. The screenshots show sample data.

### Short description

See how long you use each app on your PC, set daily limits, and take a break when the time is up.

### Product features

- Time per app, by day and week
- Daily limits for apps and categories
- Downtime and Focus mode
- Gray screen at bedtime
- Weekly report
- Windows 11 widget
- Everything stays on your PC

### Search terms

screen time, digital wellbeing, app timer, app limits, focus, usage tracker

### Copyright

© 2026 Mohammad Siam

## Submission options

### Why runFullTrust

Hearth is a desktop app (WPF and Win32) packaged as MSIX. It needs full trust to see which window is in front, which program owns it and how long since the last input, so it can count time per app. It also places its "Time limit" window over an app whose daily limit is used up. It doesn't ask for administrator rights.

### Why unvirtualizedResources

Hearth has an optional extension for Chrome and Edge that counts time per website. Browsers find a native messaging host only through a registry key under HKEY_CURRENT_USER and a JSON file that the browser itself reads. With virtualization on, the browser can't see either one, so the feature can't work.

On Windows 11 the package excludes only these places: HKCU\Software\Google\Chrome\NativeMessagingHosts, HKCU\Software\Microsoft\Edge\NativeMessagingHosts, and Hearth's own folder, %LOCALAPPDATA%\Hearth. It writes one key named com.siammohammad10.hearth under each of the two. Windows 10 doesn't support those narrower exclusions, so the package falls back to the older setting there. The app writes to the same places on both.

### Notes for certification

No account or sign-in is needed. Open Hearth Screen Time from the Start menu; a small tracker also starts and stays in the notification area.

To try a limit: use any app, such as Notepad, for a minute. In Hearth, open App timers, choose Notepad under Add a timer, set a limit and save. When the time is used up, a "Time limit" window covers Notepad. OK minimizes it, and Ignore limit lets you go on.

The widget needs Windows 11. Notification counts are off until you click Allow on the Activity page. The browser extension is optional. The app makes no network requests.

Source code: https://github.com/siammohammad10/Weekend-Projects/tree/main/hearth
