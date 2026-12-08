# The Offhand companion – paused

**Status (owner, 2026-12-02): switched off.** WoWBoxer's own "Offhand companion" (v0.7.3-beta.1 to beta.3, marked
Alpha) is not in the app any more: no checkbox, no "+1" on the client count, no "OFFHAND COMPANION" area on the map, no
`wbx --span-main`, and no Team Screen data is written. It never reached a stable release.

## What is kept
All code stays in the repo, behind the build-time switch `BuildFeatures.OffhandCompanion`
(`src/WoWBoxer.Layouts.Core/BuildFeatures.cs`, off; build with `-p:DefineConstants=OFFHAND_COMPANION` to try it):

- "Main window over both monitors": `LayoutSlot.Span`, `LayoutProfile.MainSpans`, `LayoutEngine` (span rect),
  `Presets.SpanMain` / `CanSpan`, the preset variants – with their tests.
- The monitor data add-on `WoWBoxerTopology` (`Topology`, `TopologyAddon`) that told the add-on where monitor 1 is inside
  the stretched window.
- The add-on check `TeamScreenAddOn` (looks for `WoWBoxerTeamScreen\GameArea.lua`), the canvas drawing, the
  `CompanionMonitor` picker and texts in `MainViewModel`.

With the switch off, a saved layout whose main spans two monitors is placed with the main on its own monitor, and the
next placing removes a `WoWBoxerTopology` folder WoWBoxer wrote earlier (the plan's "no spanning main" path). Nothing
else in the game folders is touched.

## The plan (for WS-M and whoever picks it up)
Not our own Offhand. Instead: **if the user has the official Offhand add-on installed, WoWBoxer works with it** – the
same way as here: the main window over both monitors, the add-on's part on the second monitor, the followers floating
on monitor 1 – and WoWBoxer only moves and resizes windows (and, if the add-on supports it, writes a small data file it
reads; nothing is sent to the game).

To do before it comes back:
1. Find out what the official Offhand add-on needs from the window (does it confine the game world itself? does it read
   any file?) and how WoWBoxer can tell it is installed (a file check, like `TeamScreenAddOn`).
2. Replace the Team Screen check and the `WoWBoxerTopology` data with what the official add-on needs.
3. Ship it behind Settings › Experimental first (docs/release-process.md §6).

The **WoWBoxerTeamScreen / GameArea integration is paused** until then: no work on it in this repo.
