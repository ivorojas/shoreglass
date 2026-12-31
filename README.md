# Shoreglass

A glass taskbar and an island for Windows 11, in one small program. No Electron, no dependencies: a single `.exe` of about 1 MB.

The interface follows the language of Windows: Spanish if Windows is in Spanish, English otherwise.

## What it does

**Taskbar**
- A floating glass bar on every monitor. It can hide itself or stay in view and reserve its space.
- Its own Start panel with search, pinned apps and the full app list.
- Clock panel with notifications, calendar and weather (now, hour by hour, next days).
- Sound panel: volume, volume per app, output and microphone, brightness, network and Bluetooth. On laptops, battery, energy saver and power mode.
- Hidden tray icons that you can drag onto the bar to keep them in view.
- Window previews, drag to reorder, `Win+1`…`Win+0`, `Win+Tab` with every window at once.

**Island**
- Sits at the top centre of each screen and only appears when there is something to show: music, notifications, timers, a call or the microphone in use.
- Move the mouse to the top edge and everything active is there at once: what is playing (even from two apps), the app using the microphone, your files and the timer.

**Also**
- Clipboard history (`Win+V`) and screen capture with markup (`Win+Shift+S`).
- Scenes: save a set of open windows and bring it back.

The taskbar, the island, the clipboard history and the captures can each be turned on or off in Settings. With the taskbar off, the Windows one comes back.

## Install

1. Download `Shoreglass.exe` from the [latest release](https://github.com/ivorojas/shoreglass/releases/latest).
2. Open it. It installs for your user only, without administrator rights, and starts.

Windows may say it does not know the program, because it is not signed: choose "More info", then "Run anyway".

It checks for updates over the internet every half hour and installs them when you are not using it. To do it right away: Settings > Updates > Check now. If a new version fails to start, it goes back to the previous one.

To remove it: Settings > Apps > Installed apps > Shoreglass. The Windows taskbar returns right away.

**Requirements:** Windows 11, 64-bit.

## Settings

Double-click the Shoreglass icon among the hidden icons, or right-click an empty spot of the bar.

## If something fails

Settings > Logs > Open creates `Shoreglass log.txt` and shows it in its folder: version, Windows build, screens, errors and recent activity. It stays on your PC until you decide to send it. Attach it to an [issue](https://github.com/ivorojas/shoreglass/issues). It lists the programs you opened from the bar and the ones with a tray icon, not window titles or what you typed.

If the bar itself stops working, the Windows taskbar comes back.

## Privacy

No accounts, no telemetry. It only goes online to check for updates on GitHub and to get the weather from [Open-Meteo](https://open-meteo.com/), which receives the city and nothing else. The clipboard history stays on your PC, encrypted for your Windows user.

## Build

```
build.cmd
```

It uses the C# compiler that ships with Windows, so there is nothing to install. The source comments are in Spanish.
