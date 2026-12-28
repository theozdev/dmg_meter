# Damage Meter

A Windows WPF prototype for watching one character's EVE Online combat log.
A separate settings window controls a compact, transparent, always-on-top meter.

## Projects

- src/DamageMeter.Core: combat-log parsing, independent of the UI.
- src/DamageMeter.App: compact WPF live meter.
- src/DamageMeter.Replay: command-line replay and diagnostics.
- tests/DamageMeter.Core.Tests: xUnit tests using the supplied logs and Black Box
  Recorder examples.
- tests/DamageMeter.App.Tests: Windows WPF animation and rendering checks.

Open DamageMeter.sln in Visual Studio, or run:

    dotnet test tests/DamageMeter.Core.Tests/DamageMeter.Core.Tests.csproj
    dotnet test tests/DamageMeter.App.Tests/DamageMeter.App.Tests.csproj
    dotnet run --project src/DamageMeter.App/DamageMeter.App.csproj

The solution currently targets .NET 9 because its SDK and Windows desktop
targeting pack were available locally. Install a supported .NET SDK and update
the target before release. Restoring xUnit requires access to the relevant NuGet
packages. The WPF tests open non-activating, off-screen windows and require a
Windows desktop session.

Personal combat logs are ignored by Git. Tests that need those logs are reported
as skipped when the corresponding local file is missing; the other tests still
run normally. The replay logs belong in `tests/DamageMeter.Core.Tests/Fixtures/ReplayLogs/`,
and the neutralization logs in `tests/DamageMeter.Core.Tests/Fixtures/Neutralization/`.
File names and expected results are specified in the replay tests.

## WPF live meter

Run the app with the command above and select one running character in the
settings window. The selector checks EVE client window titles about every two
seconds; a client at the login screen has no character name to select. When the
selected character's window disappears, its selection and meter values clear.
If the client reopens, select it again. A failed client scan keeps the previous
selection until a complete scan can confirm what is running. The meter appears
only while the selected character's EVE client is the foreground application;
it hides when switching to another client or application and reappears when the
selected client becomes active again. Log reading and display updates continue
while it is hidden. Checking the foreground window uses Windows APIs and does not
require EVE API access. When the unlocked meter itself takes focus for moving,
it stays visible until focus moves elsewhere. It starts locked and left-clicks pass through. Right-clicks that
begin over the locked meter are reserved, including short clicks. Hold one for
about 0.3 seconds to move the meter; a move cursor and outline appear, and a
temporary layer receives ordinary mouse messages until the button is released.
The meter stays locked afterward. As a safeguard, a move ends after 30 seconds.
Behavior with EVE's input handling must still be tested in game.

Alternatively, choose **Unlock position** in settings and drag the meter with
left-click, then choose **Lock position** to restore click-through. When unlocked,
right-clicking the meter opens its menu and double-clicking opens settings. The
settings window can disable or enable the meter independently of foreground
changes; closing settings exits the app. The
position and lock choice are saved in `%LOCALAPPDATA%/DamageMeter/settings.json`.
If the saved position is no longer visible on a monitor, the meter starts beside
the settings window instead.

The meter is always on top. Its behavior above EVE still needs to be verified;
exclusive fullscreen may not show ordinary desktop windows above the game.

After a character is selected, the app scans the Windows
Documents/EVE/logs/Gamelogs folder once to match it to a session using log
headers, then follows that
character's newest session. A running character can appear before its log exists;
the app waits for the log in that case.
The initial attachment starts at the end of the existing file; old combat does
not appear as live activity. When a newer session appears for that character,
the display resets and the new file is read from its beginning.

The three vertical stacks show outgoing damage, outgoing neutralization, and
incoming neutralization. Each hit or miss is shown separately, including entries
with the same timestamp. Known outgoing drone hits and misses are excluded from
the hit display, calibration, and DPS. The damage number's color compares each outgoing hit to
the latest 30 outgoing hits, including the current one: green for lower hits,
yellow near the median, and red at the high end. `MISS` is red and does not
change the hit sample. The first four hits have a neutral number and `CAL`;
coloring starts on the fifth hit. Equal nonzero hits stay at the midpoint. Each
queued hit keeps its own reference from arrival.

The damage bar represents outgoing DPS, independently of the current number.
It uses damage in the last 10 seconds according to log timestamps, including a
fixed 10-second denominator while starting up. An approximately 3-second
exponential time constant smooths the DPS. The reference follows a new high,
holds it for 20 seconds, then fades it with a 30-second time constant until it
reaches the sustained current DPS. The bar compares smoothed DPS to that
reference, so a drop becomes visible and a sustained lower level can gradually
return to full. Misses add no damage, and the bar falls as damage leaves the
window. Delayed log writes affect when changes become visible;
the log clock is assumed to match the system's UTC clock. The samples still mix
the remaining outgoing weapons and should not be read as a weapon-specific potential.

The neutralization values are the energy amounts logged in GJ. Each neut stack
uses the same gradient and animation, with separate samples of
the latest 30 incoming and outgoing amounts. A bar is the latest GJ value divided
by the highest value in its direction's sample; a repeated maximum stays full.
Each direction shows `CAL` until
five events have arrived; 0 GJ counts as an event and produces an empty bar once
calibrated. All three samples persist through inactivity and reset when the
character or log session changes. Events are queued in arrival order per row.
The experimental incoming-neut estimate is not run or shown while
its calculation is being revisited.
A backlog is displayed in the status if events arrive faster than the meter
can show them. The last event in each row remains visible until another event
replaces it, or until 30 seconds pass without any parsed combat event. Incoming
and outgoing events both count as activity, including events without a visible
bar. If the display has queued events, it shows those before clearing. The
inactivity reset clears values, bars, and the DPS reference but keeps hit and
neut calibration; changing character or log session also resets calibration. A dash means there is no
current value in that row. If a log becomes unavailable, the status changes and
the display still clears after the inactivity delay.
"Watching" means the selected file is being monitored. Client discovery confirms
only that a matching window exists, not that it is connected or writing logs.
Game-message logging must be enabled in the client. The selected file is polled
about once per second. About every five seconds, the app checks headers of the
ten most recently written logs for new sessions; directory metadata must still be
enumerated to determine which ten are newest. If more than ten other logs become
newer before a scan, a session can be missed; restarting performs a fresh scan.
Updates also depend on when the client writes them to disk.

The live event queue is temporary and is not a fight history. Under sustained
bursts it can grow while the display catches up. Only one character is followed
at a time. To use another Gamelogs directory, pass it on
the command line:

    dotnet run --project src/DamageMeter.App -- --log-directory "D:\path\to\Gamelogs"

The previous WPF replay dashboard has been replaced by the compact live view;
the replay core and command-line replay tool remain available below.

The interface uses Saira Condensed, bundled with the application. Its SIL Open
Font License notice is included in `src/DamageMeter.App/Assets/Fonts/OFL.txt`
and copied with the build output.

## Incoming neutralization estimate

The experimental core calculates an approximate number of cycling small, medium
and heavy neutralizers over a 12-second window; the live app does not use it while
its behavior is being reconsidered. For each recognized module, it counts
incoming activations in `(now - 12 seconds, now]`, multiplies by the configured
cycle time in seconds, and divides by 12. Contributions are summed by size.
Activations with 0 GJ count too. The full window is used even at startup, so the
estimate ramps up; it also takes time to fall after modules stop. It can be
fractional, and is not a count of fitted modules. Outgoing neuts are excluded.

The result keeps activations with unknown cycle times separate from the estimate;
their count is a count of events, not modules. An unrecognized size remains a
separate unknown category.

The sample `src/DamageMeter.App/neutralizer-cycles.json` maps one module name
to an estimated cycle time, but the live app does not load it at present. The
included 6 seconds for Corpii A-Type Small Energy Neutralizer is an approximation
observed in the supplied test, not a universal or authoritative cycle time.

The log's UTC timestamp determines the window when the core is evaluated.
The calculation retains the displayed source label as a group but does not yet extract or verify
individual player identities. It cannot determine exact fitted-module counts or
individual active modules from log entries alone.

## Current parser scope

The parser extracts typed incoming and outgoing damage, miss and neutralization
events from the English formats seen in the supplied logs. Damage includes the amount, direction,
counterparty, optional weapon, hit quality, timestamp, and original line. Misses
include direction, counterparty and a weapon when available. Counterparty labels
are kept as displayed; they are not interpreted as pilot or ship identifiers.
Formatting tags are removed for parsing while unknown angle-bracketed labels
remain visible. Timestamps are interpreted as UTC.

Neutralization includes direction, logged energy in GJ and the original details.
Direction uses the leading amount color from the verified log format; without a
recognized color the event remains unrecognized. A recognizable module label is
also classified as small, medium or heavy; labels without a clear size stay
unknown. This classification does not estimate distinct fitted modules. The replay classifier also
recognizes warp scramble and disruption attempts without extracting their details.
Unmatched combat messages retain their original text and line number.

This is deliberately a first slice, not complete coverage. If a damage line has
multiple possible target/weapon boundaries, the parser retains the damage and
original line but marks the combined details unresolved; it does not guess the
target or weapon. A verified static-data catalog could help resolve these cases.
Other ambiguous formats may still require further evidence. Repairs, complete
module catalog coverage, and other languages are future work.

## Replay a log

Run the replay tool with the log path as its argument:

    dotnet run --project src/DamageMeter.Replay -- .\tests\DamageMeter.Core.Tests\Fixtures\ReplayLogs\20261219_174837_1715128115.txt
    dotnet run --project src/DamageMeter.Replay -- .\tests\DamageMeter.Core.Tests\Fixtures\ReplayLogs\20261219_174837_1715128115.txt --timeline

The report shows incoming and outgoing totals, misses, last events, neutralization
counts and rolling DPS as of the last parsed event. The timeline option shows one
snapshot per event timestamp plus a final snapshot after an idle window. All
events with the same timestamp are included together; the logs have one-second
resolution. Damage and miss totals cover all supported events up to the snapshot,
including idle gaps, not automatically detected fights.

Rolling DPS is damage in (snapshot time - window, snapshot time] divided by the
full window length in seconds. The command uses 10 seconds; the core calculation
accepts another positive window. It returns zero once damage leaves the window.
Source filters apply to damage totals, DPS and last hit; miss counts and last
miss are currently independent of damage filters. DPS remains available for
replay analysis but is not part of the current live view.

The report also shows the number of damage events with unresolved target/weapon
details, other recognized combat event counts, and any unrecognized combat lines
with original text and line numbers. Zero unrecognized lines means only that the
supplied rules matched that particular log; it does not establish coverage for all
EVE log formats. See PLAN.md for milestones and acceptance criteria.

## Core architecture and future filters

The pipeline has separate responsibilities:

1. Parsing extracts incoming and outgoing hits and misses as typed events.
2. A source catalog maps verified labels to domain categories, such as drone,
   projectile turret, or laser turret. Unmatched labels stay unknown.
3. Analysis groups the original hits by category and applies a set of excluded
   categories. The result gives included totals and a per-category breakdown,
   including excluded and unknown damage.
4. A future UI can turn categories on or off by supplying a new filter and
   recalculating the view. The source events remain unchanged.

Each segmented bar uses the same WPF control and shared animation timelines.
The control receives a normalized level and display state; it does not interpret
damage or neutralization events. Their calculations remain separate: damage uses
adaptive DPS, while each neut direction scales its GJ against its own recent
maximum. The hit number's color uses its own per-hit scale.

To add a category, add a DamageSourceKind value, verified source mappings, and
tests. The filter and aggregation do not need a new branch for that category.
The UI will still need to expose and label the new option when it is implemented.

The live meter excludes the `Drone` category by default. It embeds drone and
fighter names from CCP's EVE static data export, build 3857798, including the
hybrid-drone group and localized names; EVE-O Preview is not needed at runtime.
Fighters are classified separately and remain included. Names that cannot be
identified reliably remain `Unknown` and included, so a future drone added after
the bundled data was generated may appear until the catalog is refreshed.
There are no filter controls in the UI yet. Source categories are currently a
single flat dimension; richer grouping remains future design work.

To regenerate the catalog from an EVE-O Preview static-data SQLite file:

    dotnet run --project tools/BuildSourceCatalog -- "<path to sde.sqlite>" src/DamageMeter.Core/Data/combat-sources.json

The builder reads the original SDE type and group records, handles localized
aliases and ambiguous names, and embeds the source build in the output. It is an
optional developer tool; the meter itself does not depend on SQLite.
