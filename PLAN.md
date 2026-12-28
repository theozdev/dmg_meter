# Damage Meter roadmap

This is a working plan. At the end of each milestone, review the result and use
what the logs and actual gameplay show to adjust the next milestone.

## Current progress

Milestones 1 and 2 have replay coverage for four supplied logs. The replay parses
incoming and outgoing hits and misses, checks totals against fixtures, and
calculates rolling DPS at replay timestamps and after an idle period. Other known
combat events are categorized, and unrecognized lines are retained.

The WPF prototype now uses a separate settings window and a compact, transparent,
always-on-top live meter with three segmented stacks and the bundled Saira
Condensed font rather than the replay dashboard. The outgoing hit color waits
for five samples and then compares hits to a rolling median and maximum. The
damage bar shows adaptive live DPS; weapon-specific baselines remain future work.
It follows a selected running character's newest session and displays individual
outgoing hits plus incoming and outgoing neutralization. Known outgoing drones
are excluded using an embedded static-data catalog before hit scaling and DPS.
Ingestion has been verified against replay fixtures and synthetic file changes,
including session rollover. Validation during actual EVE combat remains to be
done. The replay core and CLI remain available. The larger fixtures also verify
repair/capacitor lines remain visible and ambiguous target/weapon details are not
guessed. Incoming neuts now have a rolling, cycle-weighted estimate, exercised
against excerpts from both sides of the controlled three-to-two-neut test. Cycle
times remain explicit assumptions and unknown cycles remain visible. Review the
estimate against real fights before choosing the final display. More logs may
reveal variants needing new regression cases.

## 1. Replay and parser baseline

- Run the normal xUnit suite and replay the two supplied combat logs.
- Verify outgoing hit counts and damage totals against separately inspected logs.
- Add a way to inspect unrecognized combat lines and separate unrelated events
  from unsupported outgoing hits. Add focused regression cases for real variants.

Done when both logs replay reproducibly, the expected totals match, and unknown
combat messages are visible for review without being counted as damage.

## 2. Live combat statistics in replay

- Add incoming damage and misses, guided by real fixtures.
- Define and test outgoing/incoming rolling DPS, totals, last hit and idle decay.
- Feed replayed events through the same calculation layer intended for live data.

Done when replay shows understandable, repeatable numbers, including after idle
periods, with tests for timing boundaries and event direction.

## 3. WPF meter prototype

- Display replay data in a compact WPF panel inspired by the references.
- Test legibility, scale, colors and the behavior of hit and miss displays.
- Choose which controls and statistics deserve space based on the prototype.

Done when the panel presents replayed combat clearly and its layout has been
reviewed. Replay works without EVE running.

## 4. Live log ingestion

- Discover or select the log directory and character.
- Read new complete lines without blocking the game, handling partial writes,
  restarts, new files, truncation and relevant encodings.
- Show a clear waiting/disconnected status; do not present missing logs as zero.

Done when live behavior has been checked against file contents and replay, and
the reader's file-lifecycle behaviors have automated tests.

## 5. Gameplay overlay

- The transparent, borderless meter is draggable and independent of settings;
  add saved position and scaling controls.
- Provide click-through locked mode and an accessible way to unlock the panel.
- Test above EVE in windowed/borderless mode, including alt-tab, display scaling
  and multiple monitors; do not assume exclusive fullscreen support.
- Clarify with CCP whether this specific live combat overlay is permitted before
  using it in game.

Done when positioning and input behavior have been verified in the intended
setup and the overlay reflects the same values as the replay/statistics layer.

## 6. Personal-use polish

- Persist settings; support useful opacity, size and layout choices.
- Add handling for startup errors, log selection and missing permissions.
- Refine neutralization estimation and other events using real combat examples;
  use the verified Black Box Recorder color rule as a starting point.
- Move to a supported .NET version and prepare a simple Windows distribution.

Done when a fresh installation can select logs, display the meter and recover
from expected errors without developer tools.

## Boundaries and decisions

- Windows only; standalone C#/.NET and WPF.
- Keep parsing and statistics separate from presentation.
- Prefer real log examples and TDD; unknown or ambiguous data should remain
  inspectable rather than being silently invented.
- No client injection, memory reading, game input automation or dependency on
  EVE-O Preview at runtime.
- EVE-O Preview and Black Box Recorder are references. If code or fixtures are
  copied, preserve applicable licenses and notices.



## Architecture for filters

Parsing, source classification, aggregation and UI settings remain separate.
The core models source categories as domain values. The filter accepts any set
of excluded categories and analysis returns totals for each observed category;
neither needs a drone-specific or weapon-specific branch. Filters operate on
retained events so a UI setting can recalculate without re-reading the log.

Unknown sources are visible and included by default. Select and integrate a
verified source catalog before exposing a complete drone or weapon filter. The
current source categories are a flat model. Model richer groupings and additional
event types from real requirements rather than assuming this is the final event
taxonomy.
