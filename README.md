# Damage Meter

A compact Windows overlay for EVE Online combat logs. Damage Meter follows one character's live game log and shows outgoing damage and incoming and outgoing energy neutralization as animated, segmented meters.

## Install and run

1. Download the Windows x64 ZIP from [Releases](https://github.com/theozdev/dmg_meter/releases).
2. Extract the entire archive and run `DamageMeter.App.exe`.
3. Start EVE Online, select a running character in the settings window, and switch to that character's client.

Enable game-message logging in EVE so the app can read combat events. Windowed or borderless mode may be necessary for the overlay to appear above the game.

The meter appears while the selected character's client is active and hides when you switch to another application or character. Log monitoring continues while it is hidden. If the selected client closes, select the character again after reopening it.

## Using the overlay

The three meters, from left to right, show:

- **Outgoing damage:** the latest hit or miss, with a bar representing recent outgoing damage per second (DPS).
- **Outgoing neutralization:** the latest energy neutralized from a target, in GJ.
- **Incoming neutralization:** the latest energy neutralized from you, in GJ.

The meter starts locked: left-clicks pass through to EVE. Hold right-click over it for about 0.3 seconds and drag to move it. Right-clicks that start over the locked meter are reserved, including short clicks. You can also unlock the position in settings and drag with the left mouse button. The position and lock setting are saved between runs.

Use the settings window to hide or show the meter. Closing settings exits the app. Each displayed value remains until the next event; after 30 seconds without combat activity, the display clears once any queued events have been shown.

## How the meters work

### Damage

The number shows each outgoing hit or `MISS`. Known drone damage is excluded from the display and DPS calculation; damage whose source cannot be identified remains included. Hits are compared with the most recent 30 outgoing hits: lower hits are green, hits near the median are yellow, and higher hits approach red. A miss is red and does not change the hit sample. `CAL` appears until five hits have been recorded.

The bar is a relative indicator of recent DPS, not an absolute measure of a weapon's maximum potential:

1. Sum outgoing damage in the last 10 seconds and divide by 10.
2. Smooth that DPS with an exponential moving average using a three-second time constant.
3. Compare the smoothed value with a recent peak. The reference holds for 20 seconds, then decays gradually with a 30-second time constant toward current performance.

This makes changes visible while allowing the bar to adapt during a longer fight. Sustained lower and higher DPS can both eventually reach a full bar. Different weapons currently share the same damage sample.

### Neutralization

Each value is the amount of energy recorded in the log. Incoming and outgoing neutralization have separate samples of the latest 30 events. Each bar compares the latest GJ value with the highest value in its own recent sample; `CAL` appears until five events have been recorded. A zero-GJ event is still shown and may indicate that the target has no capacitor energy left.

The bars show relative logged amounts, not the number of neutralizers or their absolute potential.

### Animation and event timing

All three bars use the same segmented control. A green-to-yellow-to-red gradient fills 20 segments. When a level changes, a leading layer moves to the new value over 220 ms and a dimmer trail follows over 650 ms, both using sine ease-out. New events add a brief pulse.

Hits and neutralization events are queued separately and displayed in order, even when multiple entries share a log timestamp. Each displayed event has at least 100 ms before the next one in its queue. Event timing depends on when EVE writes to the log, so a busy queue or delayed log writes can delay the display.

## How it reads logs

The app discovers running EVE characters from client window titles and follows the selected character's newest game log. It starts at the end of an existing log, so earlier combat is not replayed as live activity. When a new session log is found, the display resets and the app follows the new file.

The parser handles the supported English damage, miss, and energy-neutralization formats. Overview labels and unfamiliar combat messages can vary, so some events or damage sources may not be recognized. The overlay uses the log files and Windows foreground-window information; it does not require EVE API access.

## Build and test

The project targets .NET 10 and uses WPF. On Windows, install the .NET 10 SDK or a compatible newer SDK, then run:

```powershell
dotnet run --project src/DamageMeter.App/DamageMeter.App.csproj
dotnet test DamageMeter.sln
```

For a framework-dependent Windows build, run:

```powershell
dotnet publish src/DamageMeter.App/DamageMeter.App.csproj -c Release -r win-x64 --self-contained false
```

That build requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) on the destination computer. The published 0.0.1 alpha was built for .NET 9 and includes its runtime; this source targets .NET 10 for future builds.

Some replay tests use private combat logs that are not included in the repository. Those tests are reported as skipped when the corresponding logs are unavailable. The WPF tests require a Windows desktop session.

The app uses [Saira Condensed](https://www.omnibus-type.com/fonts/saira/). Its SIL Open Font License is included with the source and release package.
