# CLAUDE.md – WoWBoxer (the window app)

Free, MIT-licensed Windows app (C# / .NET 10 / WPF) that starts Battle.net and places 2–N World of Warcraft
windows in a chosen layout. Part of the WoWBoxer project (manual multiboxing: one key press = one action on one character).

Product name: **"WoWBoxer"** (the app; "WoWBoxer Window Layouts" until 0.6.0), exe `WoWBoxer.exe`. The in-game addon is the
"WoWBoxer AddOn". Internal ids stay `WoWBoxer.Layouts` (Velopack packId, settings folders, assemblies, namespaces, repo, `wbx`).

## Read first
1. `docs/plan.md` – the plan: rules, stack, architecture, v1 scope, milestones M0–M6, test plan.
2. `docs/research-window-program.md` – research behind the decisions (signing, DPI, pitfalls).
3. `reference/ForeverLauncher.ps1` – the working PowerShell prototype. Port its `FmWin` C# class and its rules.
4. `CHANGELOG.md` – what has been done so far.

## Product goal
A real, modern desktop app that is clearly better than WowOpenBox: Windows 11 look (dark theme, Mica), a visual
monitor canvas with drag-and-drop layouts, presets, one-click "Start squad", Identify & assign, tray, first-run
screen, installer + auto-update. The CLI (`wbx`) is only the engine and test harness.

## Working rule: autonomy
- Never involve the owner in anything you can fix, test or check yourself. Verify visually yourself:
  `wbx snap` saves a PNG of each WoW window (read-only); look at them to judge action bars/minimap.
  Screenshot the app to review its UI.
- Only stop for things that truly need his hands/eyes in the game (pressing Play, logging in, in-game options)
  or his decisions. Batch those into ONE short numbered checklist, then keep working. Ask for permissions directly.
- UI direction lives in the project folder: `02_Spec/Window-app-design-notes.md` and the mockup `02_Spec/Window-app-mockup/`.
  Re-read them at the start of every milestone and before each UI pass; note what you used/rejected in the notes'
  "Claude Code status" section.
- Continue through the milestones without waiting. After each milestone: `[WS-C]` entry in LOG.md, row C in
  00_Workstreams.md (project folder, in English).

## Hard rules (never break)
- The app only moves, resizes and restyles windows. **No keystrokes, no mouse events, no input hooks,
  no round-robin, no focus-switch hotkeys, no memory reading, no injection, no login automation.**
- Never steal focus: `SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS`.
- One exception, by the owner's decision (2026-10-28): a built-in switch for Windows' own hover-to-activate setting
  (`SystemParametersInfo` ACTIVEWINDOWTRACKING/-TIMEOUT/-ZORDER). A Windows setting, never input. Off by default,
  only on the user's click, original values kept and restored (Settings, on quit if chosen, uninstall hook).
  Turned off again when the app quits (owner, 2026-10-29; a Settings switch, on by default).
  Since 2026-10-29 it is THE WoWBoxer way to switch windows: no warning notice, no advice about other ways to switch.
  State facts only ("a Windows setting; it sends nothing to the game; WoWBoxer never sends keys or clicks").
  Never write "approved", "allowed by Blizzard" or "100% safe".
- Second exception, by the owner's decision (2026-11-02): **window swap hotkeys** (Settings › Advanced, off by default,
  beta channel first). Global hotkeys via `RegisterHotKey` (MOD_NOREPEAT) – not an input hook: Windows hands only the
  registered combination to the app, and that key press never reaches the game. A swap only moves/resizes windows
  (client into the main slot, the client there into its old slot); it never changes focus, never activates a window and
  never sends input. The UI shows the owner's note: "Moves windows only – nothing is sent to the game. Blizzard has not
  ruled on window-swap tools; use at your own judgement."
  Extended by the owner's decision (2026-12-08) with **layout hotkeys** (Settings › Advanced, its own switch, off by
  default), same limits: `RegisterHotKey` (MOD_NOREPEAT), Next/Previous layout and Layout 1–10 (each a preset or a saved
  layout). A switch does exactly what picking that layout in the app does, through the same code path – it only
  moves/resizes windows, never changes focus, never activates a window, never sends input, never shows a dialog. Same
  owner's note in the UI. No other hotkeys, no focus switching, no round robin.
- Third exception, by the owner's decision (2026-11-10): **"Sound follows the main window"** (off by default, beta
  first). Sets the per-process level/mute of the WoW client processes in Windows' volume mixer (Core Audio
  `ISimpleAudioVolume`) – the client in the main slot (or the active one) plays, the others are muted or turned down.
  A Windows mixer change, never input; nothing is sent to the game; other programs' audio is never touched. Each client
  exe's own level is saved first and restored when it is turned off, on app exit and on uninstall. "Sound in Background"
  in Config.wtf is only read, and written only on the user's click while every client of that install is closed (backup).
- Fourth exception, by the owner's decision (2026-12-22): **"Hide the Windows taskbar while WoWBoxer runs"** (Setup,
  next to Hover to activate and Remove title bars; off by default), so layouts can use the full screen height.
  Windows' own taskbar auto-hide state through the
  documented shell call (`SHAppBarMessage` ABM_GETSTATE/ABM_SETSTATE). A Windows setting, never input; only on the user's
  click. The user's own state is saved first and restored when it is turned off, on app exit and on uninstall. When the
  work area changes, the layout is fitted to it and – unless stopped – the open windows are placed again; focus never changes.
- No telemetry. Logs stay local.

## Lessons from the prototype (keep them)
- Find WoW windows by process name (`Wow*.exe`) and path (`\World of Warcraft\`), not only by window class.
  Classic Era 2026: class `waApplication Window`, exe `WowClassic.exe`. Forever: unknown until launch (4 Nov 2026).
- 5:4 minimum aspect before WoW letterboxes (own measurement; make it a setting).
- WoW resizes itself while loading: re-apply placement for ~30 s per new window.
- **Removing the title bar breaks WoW's UI** (action bars/minimap drawn at the wrong size). Field-tested
  2026-10-27 with 3 Classic Era clients: the 2 px resize nudge does NOT fix it; keeping title bars does.
  So borderless is opt-in (`--borderless`) and framed windows are placed by their visible edges
  (DWM extended frame bounds), so there are no gaps. Since v0.7.0-beta.2 borderless uses popup chrome (`WS_POPUP`,
  window = game area, 1 px nudge; contributed by Limerobin, PR #1): character screen checked on 3 Classic Era clients
  2026-11-02 (`tools/borderless-check.ps1`); in-game action bar/minimap/mouse still to be confirmed. Keep it opt-in. Aspect was not the cause: 805×664 (1.21) renders fine.
- `wbx capture` saves any hand-made arrangement (Windows Snap etc.) as a layout file – the escape hatch
  when a preset does not suit a setup.
- Per-Monitor-V2 DPI. Detect admin mismatch (UIPI) and tell the user instead of silently elevating.
- Diagnose report and log file from day one.

## Working rules
- Repo is **public (MIT) since v0.3.0**. Never commit personal data (real names, emails, account or character names,
  paths with user names, Diagnose reports). Commit as `WoW-Multiboxing <348792173+WoW-Multiboxing@users.noreply.github.com>`.
- Releases: `docs/release-process.md` (the order and rules) and `docs/releasing.md` (the mechanics). main = stable:
  new work on `feature/*` branches (CI on every push/PR), merged only with green CI + the owner's checklist; dev build
  `tools/dev-build.ps1 -Install`; beta tag `vX.Y.Z-beta.N` (pre-release, Beta channel) → N quiet days → `vX.Y.Z` on the
  same commit. Risky features go behind Settings › Experimental (`ExperimentalFeatures`), off by default.
- Owner's reference setup: one monitor, work area 2560×1392, 3 clients (main 1690×1392 left, two 870×696 stacked right).
- Build and run on Windows (Claude Code on the owner's PC). CI on GitHub Actions (`windows-latest`) must stay green.
- Keep `CHANGELOG.md` updated, small commits, clear messages. Code, UI and docs in English.
- The owner's project notes (written in English since 2026-10-29) live outside this repo in a private project folder
  (path kept in the maintainer's local notes). After each session, add a short `[WS-C]` entry to its `LOG.md`
  and update row C in its `00_Workstreams.md` if you have access.
