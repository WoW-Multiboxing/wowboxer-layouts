# Known issues and limits

Newest first. "Workaround" is what to do today; "Plan" is the fix.

## Open
- **A UI add-on's layout is broken after a swap in combat** (reported 2026-12, Ellesmere UI): a swap changes only the
  window's size, place and "on top"; WoW does not let add-ons move protected frames in combat, so an add-on that lays
  itself out by window size can't follow until combat ends. *Workaround:* swap out of combat. No "wait until combat ends"
  option: the app never reads the game.
- **Maximised windows with title bars removed** are not recognised as maximised by the user (they have no title bar to
  maximise with); the rules for a window the game resized apply.
- **Layout hotkeys: a preset slot changes the layout in use** (v0.7.4, by design). Layout N set to a preset does what
  a click on that preset's card does: the selected saved layout becomes that preset (names and classes stay) and is
  saved. To switch between fixed arrangements without changing them, give the slots saved layouts instead. A switch
  away from an unsaved Custom arrangement never asks (a dialog would take the focus from the game): the arrangement is
  kept as a draft, as Esc does in the question.
- **Hover to activate stops working while CurseForge is open** (reported 2026-12-07 by a player on v0.7.1: 2 clients,
  borderless, delay 0 ms, bring to front off; normal again after CurseForge was force-closed). Not reproduced here:
  testing it would mean opening CurseForge's overlay next to a running client and moving the mouse between real WoW
  windows, which the automatic tests never do. *Workaround:* close CurseForge fully (also its tray icon) while playing.
  Since v0.7.3-beta.4 Activity says this once when hover is on and a CurseForge or Overwolf process runs (the app only
  reads the process list), and Help › Common problems lists it.
- **Hover lag of 0.5–1.5 s in Main + side and Grid, none in Overlays** (reported 2026-12-04…08 by two players; one saw
  the same with PowerToys, and it went away by itself after 15–20 hovers). What WoWBoxer does on a window switch: its
  "on top" guard gets Windows' foreground event out of context (Windows does not wait for it), reads the "on top" bit of
  each WoW window and changes nothing unless it differs from the layout – in Main + side and Grid no window is on top, so
  it never changes anything there. Sound follows the main window (beta, off by default) looks at the active window every
  200 ms only in its "active window" mode. Nothing else runs per activation. *Workaround:* hover delay 0 ms. Not
  reproduced (the tests never activate a WoW window).
- **A client will not move to the other monitor** (reported on v0.7.1, Forever, 5 clients, two 1920×1080 monitors).
  `/console gxRestart` in that client fixed it; then Re-arrange. In Help › Common problems since v0.7.3-beta.4.
- **While started, the app moves windows on its own.** A window you drag away by hand stays where you put it (only the
  first 30 s of a new window are guarded); Re-arrange puts it back. Since the Start/Stop button the app **opens stopped**
  (found by the owner: opening it during a Retail session moved the Retail windows into the layout). Press Start placing
  windows, or turn on Settings › Start placing windows when the app opens. Any WoW install counts, so Stop it before
  playing a WoW version you do not want placed.
- **Mixed installs:** the squad follows the install with the most open windows. Two installs with the same count keep
  the squad on the one it already follows. "Include" (until restart) lets the other install's windows join as extra
  windows or into free slots.
- **Auto-fit is still Classic Era only** (Forever's bar not verified); Settings › Action bar shows which install it uses.
- **"Open N WoW clients" opens login screens only** – Battle.net's own launch logs in the account selected there and
  can disconnect a running client, so it is never used. "Open Battle.net instead" just starts Battle.net.
- **Classes are not detected.** The app cannot see which character a client plays (no memory reading, and the WTF
  files hold no class). Class and name are set by hand per slot; "Unknown class" until then. *Plan:* the WoWBoxer
  addon writes character/class to its SavedVariables (`docs/classes-and-accounts.md`).
- **Which WoW account is in which window cannot be known from outside.** All clients have the same command line;
  logs are shared. The user picks the account per slot once (Squad tab); "last played here" is a hint from folder
  times, never a fact.
- ~~The UI Scale fix is not yet confirmed inside Classic Era~~ – confirmed 2026-10-27 (0.93 → whole bar in 830×664).
  Remaining limit: **one UI Scale per install**, so the main window's UI shrinks with the followers' (0.93 is barely
  visible). Per-window bar scaling needs the addon (backlog 2a). Old note: Where it is stored is now verified on the Forever client
  (1.60, same engine): WoW keeps `useUiScale`/`uiScale` in the shared `WTF\Config.wtf` and rewrites it on exit, so
  one value applies to every client of an install. "Fix action bar" writes that one value (smallest the squad needs,
  e.g. 0.93 for the owner's 5:4 followers) – only while all clients of the install are closed, with a backup. Whether
  Classic Era 2026 reads it the same way, and that the bar then fits, needs one restart of the owner's clients.
  *Workaround today:* "Shorten window instead" (4:3 game area). Edit Mode's per-account file is still never written.
- **Forever opens in "Windowed (Fullscreen)"** (`GxMaximize 1`, borderless 2560×1440). In that mode the client
  maximises itself again after a move, so it cannot be placed (seen 2026-10-27). *Workaround:* in game set Display
  Mode = Windowed once. *Plan:* offer to write `GxMaximize "0"` while the Forever clients are closed (backlog).
- **Always on top with hover to activate** (the app's switch for the Windows setting): with *Bring window to front*
  on, hovering raises a window only within its band, so floating followers that are "on top" stay above a non-topmost
  main. If the *main* is also "on top", hovering it can raise it over overlapping followers – keep the main off "on
  top" in overlay layouts (the Overlays preset does). With *Bring window to front* off, nothing is raised at all.
- **Hover to activate changes a Windows setting for your user.** It sends nothing to the game; WoWBoxer never sends
  keys or clicks. The app never turns it on by itself and keeps the user's own values (Settings › Restore, on quit if
  chosen, always on uninstall). A portable copy has no uninstall step: use Restore before deleting it.
- **"Launch all" cannot pick accounts.** Starting clients with Battle.net's auto-login would log in the account
  selected in Battle.net (and could disconnect a running client). The app only opens login screens; the user logs in.
- **Tray menu, file dialogs, monitor plug/unplug and one-monitor PCs are not covered by the automatic tests** (need
  real shell input or hardware changes). Tested by hand in earlier runs where noted in `docs/test-plan.md`.
- **Release builds are unsigned** until SignPath approves; Windows SmartScreen will warn on the installer.
- **Idle clients get disconnected by the game** after about 30 minutes without input (seen during the unattended test
  run). Not caused by the app; the app sends no input and must not.
- UI Automation does not list the app's small dialogs (prompt, yes/no) at desktop level; `tools/ui-sweep.ps1` finds
  them by window handle. No effect for users or screen readers that follow focus.

- **Auto-fit is Classic Era only.** Forever's action bar/UI after login is not checked yet, so the app does not set
  its UI Scale by itself (the Fix action bar button still works there).
- **Always on top with hover to activate between real WoW clients is not auto-tested**: the tests never activate a WoW
  window (rule). Foreground switches between our own windows, external on-top changes and moves are tested (24/24).
- **One UI Scale per install**: the main window's UI shrinks a little too (0.93). Per-window bar scale = addon (WS-E,
  opt-in, `bridge.barFit`).

## Fixed in v0.7.3-beta.4 (2026-12-08, #help)
- **Clients in small slots went "Awaiting"** (a custom layout with 4 small windows on top of the main): a WoW window
  smaller than 300×200 was not counted as a game window, so a placed client dropped out of the squad. Now 100×75, below
  the editor's smallest slot (160 px). Test: `SmallSlotTests`.
- **The app window opened partly off-screen on a small laptop** (1440×900 does not fit 1366×768 at 125 %): it is now
  fitted into its monitor's work area. Test: `AppWindowFitTests`.

## Fixed in v0.2.3 (2026-10-27, owner's test of v0.2.2)
- **Always on top "sometimes works, sometimes not".** Causes found: (1) on-top was only applied with "Move WoW windows
  live" on; (2) the app's list of open windows was only refreshed while the Squad tab was open – the owner only uses
  Setup, so clients started later never got their on-top; (3) after Start squad the rows used launch order instead of
  the watcher's slot mapping. Fixed all three, plus a passive guard (WinEvent hooks for foreground, location and
  reorder changes – listening only) that puts on-top right again when anything changes it. Pin on the map and on each
  squad row shows the real state. `tools/topmost-check.ps1`: toggles with live off + disturbance rounds.
- **The UI Scale fix needed a manual click:** Auto-fit action bar (default on) writes it whenever the clients are closed.
- **Squad and Setup overlapped:** merged into one screen.

## Fixed in v0.2.2 (2026-10-27, owner's test of v0.2.1)
- **Always on top never worked for the main window and could not be turned off for followers.** "On top" was only
  applied when a window had to move (main windows are usually already in place), and "not on top" never sent
  HWND_NOTOPMOST. Now set and cleared on every placement, at app start and on every edit (live on). Verified with
  WS_EX_TOPMOST on the real windows (`tools/topmost-check.ps1`).
- **A Forever window was pulled into the Classic Era layout.** Windows are now filtered by game, from the exe's
  install folder (`_classic_era_`, `_forever_` …; exe names are shared between games). Each game has its own layouts.
- **The action-bar mark was a guess from the layout.** It is now measured on the open window (game area + UI Scale);
  the threshold for "buttons clipped" was corrected to 1.26 after the owner's follower screenshot (1.25 cuts the bags; 1.269 shows every button).
- **Fixes were not visible:** the CLI and app reported version 0.1.0 (never bumped). Version now in the title bar and
  About, and "What's new" appears once after an update.

## Fixed (2026-10-27)
- Resize nudge could leave a window 2 px too small (owner's Start squad at 16:02: 830×694). Nudge is off by default;
  when on, the window is re-placed afterwards.
- Squad rows showed old trio classes (guessed colours). Classes are now never guessed.
- Rows showed "Waiting" for open windows that sat in each other's slots; first look now matches windows to the slots
  they occupy, and "Not in place" is shown for open-but-elsewhere windows.
- Dragging a squad row onto a name box did nothing (the text box took the drop); dragging unnamed rows did not move
  the real windows. Both fixed.
- Start squad ignored the rows' order (used launch order). Fixed.
- A second start with `--start NAME` (desktop shortcut while the app runs) only showed the window. Fixed.
- Opening the app ran a live arrange; the window being edited was drawn under its neighbour; app counted itself as a
  WoW client; activity list crash when scrolling (earlier fixes).
