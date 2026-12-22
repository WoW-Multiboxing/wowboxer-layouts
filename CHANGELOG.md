# Changelog

## Unreleased (Dev) – quality-of-life round
Dev build only (WoWBoxer Dev); no beta or stable yet.

- **WoWBoxer Dev: Reset to first start** (last panel in Settings, or `--reset-first-start`): asks, then restarts like a new
  install – welcome screen, first-time notes and Ko-fi card start over; layouts, drafts, squad rows, hotkeys and WoW paths
  are kept. Not in the normal app.
- **WoWBoxer Dev: reset arrow for the Ko-fi card**: hover the gap just right of **Support** in the title bar (or Support
  itself) and a small teal arrow appears. A click asks, then takes "I've already supported WoWBoxer" back and shows the
  card in Setup. The start count, "a squad has started" and every other setting are kept. Not in the normal app.
- **Health check** (Help tab): the things that most often spoil a squad, each with OK / Note / Warning and what to do –
  display mode per WoW install, administrator rights, Windows display scaling per monitor, Smart App Control (and what
  its block 0x800711C7 means), action bars and UI Scale, Max Background FPS, Efficiency mode on the WoW clients and the
  graphics card. Only read; a **Fix** button only where WoWBoxer may put it right itself, on your click: **Make
  windowed** writes plain Windowed into that install's Config.wtf while all its clients are closed (backup kept). The
  result is in Diagnose and Report a problem too. `wbx health` prints the same.
- **Settings › Performance** – every switch off by default, only on your click, put back when you turn it off, close
  WoWBoxer or uninstall it. Only WoW's own processes and Windows' settings for the WoW programs; nothing is sent to the game.
  - **Max Background FPS** per install, with a suggestion for your client count (never below 30): written into
    Config.wtf only while all clients of that install are closed (backup kept); **Put back** restores it.
  - **Keep WoW out of Efficiency mode**: Windows' power throttling off for the WoW clients only. No CPU affinity.
  - **Main client priority Above normal**: the client in the main slot; follows every swap; the others keep their own.
  - **Use the high-performance graphics card for WoW** (only shown with two or more graphics cards): Windows' own
    graphics preference for the WoW exes, the old value kept.
- **Names, classes and levels from the WoWBoxer AddOn**: each row in Your squad shows the character the AddOn saw last
  on that row's WoW account – name in its class colour, with its level – as soon as you log out or /reload (WoWBoxer
  watches the AddOn's file). Each name stands on the row of
  the window that really runs that character, also when the clients were started in another order or swapped: WoWBoxer
  reads the AddOn's mark in the window, or sees which client saved an account's files at /reload or logout. Until it
  knows, the row says "not matched" and shows no name. The mark in the window beats an account, name or
  class set for the row: those are kept and used while the window's character is not known, and the row tells you when they
  differ. Your squad, the map, Identify (now "Ann · Priest", never "Wow.exe"), window titles, swap messages and live
  previews all use the same answer. Names in the log are masked. `wbx names` shows what the
  AddOn saved per account.
- **Settings › Windows** has three new switches, all off by default:
  - **Pick the layout for my monitor setup**: WoWBoxer remembers the layout you last used with each monitor setup
    (laptop alone, laptop at the desk …) and picks it again when Windows switches to those monitors – the same as
    picking it yourself. A note on the map says so, with **Undo**.
  - **Start with Windows**: WoWBoxer opens in the tray when you sign in (Windows' own start-up list, your user only).
    Uninstalling removes it.
  - **Start placing when a WoW client appears**: a stopped WoWBoxer starts when a new client of your squad opens. Other
    programs, games and WoW versions are still left alone.
- **Layout links** `wowboxer://layout/WBX1:…` (for the website's layout gallery): a click opens WoWBoxer's normal
  "Paste a layout code" dialog with the code filled in, its check line and a small preview of the layout. Nothing is
  applied by itself – OK adds it to your saved layouts, as a pasted code does. If WoWBoxer is already open, the link goes
  to it. The link type is for your Windows user only and is removed when you uninstall.
- **Streamer titles** (Settings › Windows, off by default): WoW windows are titled "WoWBoxer 2 – Priest" – number and
  class, no character names – handy for OBS window capture. "Title WoW windows with the character names" now also uses
  the name from the WoWBoxer AddOn. Turning titles off, and closing WoWBoxer, give each window its own title back
  (until now the "WoW - name" title stayed until the client closed).
- **Live previews** (Settings › Experimental, off by default): a small always-on-top WoWBoxer window with live pictures
  of your followers – or the windows you tick – each with its name and a border in its class colour (Windows' own
  window thumbnails). View only: a click on it does nothing, it never takes the focus, and nothing is sent to the game.
  Drag it where you like; it stays there.
- **Setup says when a layout has its own window rules**: a layout card keeps the open layout's rules (Narrowest window
  shape, Remove title bars, Cover the taskbar area), so its sizes can differ from the standard ones. A line under the cards
  now says so in plain words – "This layout uses 5:4 windows (standard is 4:3)." – with **Use defaults**: the same as
  Settings › Window rules › Use the defaults, one Ctrl+Z step. Hidden when the rules are the defaults; nothing is reset by itself.
- **WoWBoxer Dev has a teal crest** at the top left of the title bar, the same as its taskbar icon, so the two apps are
  told apart at a glance. The normal app keeps its gold crest.
- **Hide the Windows taskbar while WoWBoxer runs** (Setup, next to Hover to activate and Remove title bars; off by default): Windows' own "Automatically hide
  the taskbar" on every monitor, so layouts use the full screen height. A layout that is still its preset is rebuilt for
  the new height and the open windows move at once (not while stopped). Your own taskbar setting is saved first and comes
  back when you turn it off, close WoWBoxer or uninstall it. A Windows setting – nothing is sent to the game.
- Layouts follow the taskbar: when it is hidden, shown or moved in Windows, WoWBoxer places the windows again for the new
  usable area (until now they stayed where they were until Re-arrange).
- **Main window volume** for "Sound follows the main window": a second slider next to Followers (Setup and Settings) sets
  the client that plays, in % of its own level – 100 % (the default) is its own level, 0 % mutes it. Live while you drag,
  follows every swap, remembered. Only the WoW clients in Windows' volume mixer; every client still gets its own level
  back when you turn it off, close WoWBoxer or uninstall it.
- **The note under "Hover to activate windows" can be closed** (Setup): a small ✕ hides it until WoWBoxer starts again,
  **Do not show again** hides it for good. **Settings › Windows › Show the note about hover to activate in Setup** brings
  it back. The text itself is unchanged.

## Details – Unreleased (Dev)
- Hover note: setting `showHoverNote` (on by default; "Reset to first start" in WoWBoxer Dev shows the note again). The ✕ is
  not saved. `tools/layout-check.ps1` presses all three in the real view and reads the saved settings back.
- Taskbar: `SHAppBarMessage` ABM_GETSTATE/ABM_SETSTATE, read back after each write (`Taskbar`, `TaskbarHiding`, tests
  `TaskbarHidingTests`); settings `hideTaskbar`, `taskbarOriginal`. Kept hidden over an update restart. An Explorer that
  restarted is hidden again; a taskbar shown in Windows' settings turns the switch off. Work area changes arrive as a
  settings change (`UserPreferenceChanged`), not a display change (`WorkAreas`). `wbx taskbartest` checks the real taskbar;
  `tools/layout-check.ps1` checks the app with a made-up one.
- Main window volume: setting `soundMainPercent`. A level set by hand in Windows' mixer on the client that plays becomes its
  own level only while the slider is at 100 %; below that the saved own level stays as it was (`SoundFollowTests`).
- Health check rules are pure and unit-tested (`HealthCheck`, `HealthCheckTests`); facts come from Config.wtf, DXGI
  (graphics cards), `HKCU\Software\Microsoft\DirectX\UserGpuPreferences`, Smart App Control's policy value
  (`HKLM\…\CI\Policy\VerifiedAndReputablePolicyState`, read only) and `GetProcessInformation(ProcessPowerThrottling)`.
- Performance: `SetProcessInformation(ProcessPowerThrottling)` with EXECUTION_SPEED controlled and off (Off = nothing
  controlled, Windows' default); priority via the process's priority class; graphics preference `GpuPreference=2;`
  keeping other keys of the value (`GpuPreference`, `MainPriority`, `BackgroundFps`; tests `PerformanceTests`, and
  `PerformanceCallsTests` on a throwaway process). Background FPS suggestion: about 120 frames shared by the background
  clients, 30–60 in steps of 5 (2–3 clients 60, 4 → 40, 5+ → 30).
- AddOn bridge reader (`BridgeCharacters`, tests `BridgeCharactersTests` with made-up fixtures): reads the AddOn's
  version 1 (`character`, `realm`, `class`, `level`, `savedAt`, optional `slot`) and the QoL contract (`v`, `updated`,
  `chars["Name-Realm"]`, `last`), read-only and shared (never locks the file for WoW); a cut-off file reads as nothing.
  `slot` matches an account to a slot only where no account is picked and the account is not picked elsewhere. A
  `FileSystemWatcher` on `WTF\Account\*\SavedVariables\WoWBoxer.lua` (1.5 s debounce). Report a problem hides the
  AddOn's character names too.
- Monitor setup key (`MonitorSetup`, tests `MonitorSetupTests`): monitor count, sizes, scaling and the primary, left to
  right – positions left out, so moving a monitor in Windows' settings is the same setup. Judged 3 s after the last
  display change (monitors blink while Windows wakes); at most 20 setups remembered. The switch uses the layout hotkeys'
  path (`SwitchTo`), so it does exactly what picking the layout does. Start with Windows: `HKCU\…\Run` value
  "WoWBoxer" / "WoWBoxer Dev" = Velopack's launcher with `--tray`.
- Deep link (`DeepLink`, tests `DeepLinkTests`): `HKCU\Software\Classes\wowboxer` → Velopack's launcher with `"%1"`,
  registered by installed copies at start (not from bin, not in demo); quotes, case, extra slashes, a query and browser
  escaping are ignored; other link kinds and links over 16 KB are refused. A running copy gets the link through the
  single-instance hand-over (`pending-args.txt`).
- Titles (`WindowTitleText`, `WindowTitles`; tests `WindowTitleTextTests`, `WindowTitlesTests` on a throwaway window):
  checked first that WoW keeps a title it is given (Forever, 60 s in game, 2026-12-22). The window's own title is read
  before the first change; a title is written again only when the wanted one changes (name or class edited, style
  switched), checked once a second while placing.
- Window identity (prototype, not used by the screens yet; `docs/window-identity.md`): `WindowMarkCode` reads the AddOn's
  window mark, `WindowIdentities` keeps who runs where per process, `WindowIdentityReader` reads the windows with
  `PrintWindow` only, `ClientWriteSampler`/`ClientAccounts` see which client writes an account's files. `wbx identity`
  prints window → character. Tests: `WindowMarkTests`, `WindowIdentityTests`, `WindowIdentityReaderTests`.
- Live previews: `DwmRegisterThumbnail` into a `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` window (`PreviewWindow`,
  `Thumbnails`); tiles 220 wide in each client's own shape (`PreviewLayout`, tests `PreviewLayoutTests`); updated once a
  second, thumbnails made once per window; experimental id `live-previews`.

## v0.7.8 – A thank-you to everyone who bought a coffee (unreleased)
- **Supporter thank-you:** a slim line at the bottom of the window with everyone who supported WoWBoxer on Ko-fi in the
  last 14 days – every name, all the same size, no amounts. It rolls by slowly and stops while the mouse is over it. With
  animations off (in Windows or in WoWBoxer) one name at a time fades in instead. Empty list, no line.
- **Turn it off** in Settings › Windows › Show supporter thank-you.
- **About › Supporters** has the same names as a list.
- The names come from wowboxer.com, at most once a day, together with the community links. Nothing is sent, and the same
  switch (Check for updates) turns it off.
- **The coffee buttons name no amount any more:** they just say **Buy me a coffee**. You choose on Ko-fi.

## Details – v0.7.8
- `links.json` has a new optional key `kofiSupporters` (https on wowboxer.com only, no compiled-in value). The file:
  `{ "updated": "…", "supporters": [ { "name": "…" } ] }`. Without the key or the file there is no line and no list.
- Same rules as links.json (`DailyFile`): asked for at most once in 24 hours, also after a failed try; offline or a broken
  answer keeps the copy on this PC, for 14 days at most (the time the list stands for).
- Names are plain text: one line, no control, invisible or direction characters, at most 32 characters (`SupporterList`).
- The line stands still while the window is minimised or in the tray (`SupporterLine`). Tests: `SupporterTests`.
- WoWBoxer Dev: a newer dev build is installed at the next start without a question; an open What's new window no longer
  stops Dev from looking for builds, and a failed download is tried again.
- For looking at it without the website: `WoWBoxer.exe --demo --supporters FILE`.

## v0.7.7 – Maximise a window, clearer AddOn hints, WoWBoxer always opens (unreleased)
Fixes for what you reported on Discord:

- **Maximise a small window to see it full screen** – WoWBoxer leaves it alone, also when it floats on top. Restore it
  and it goes back to its slot, on top again. (0.7.6 took it for a resize by the game and put it behind the main window.)
- **"Needs the AddOn" now says what is missing** when you have the WoWBoxer AddOn: update it to 1.3.0 or newer, turn on
  Setup › Fit action bars, or log in once on that WoW account. The map follows after /reload or logging out.
- **Starting WoWBoxer again always shows it.** When it already runs in the tray, its window comes to the front. If the
  running copy can't be reached (started as administrator) or hangs, you get a plain message.
- **No more silent crash at start:** if WoWBoxer can't start, it says so and writes the details to its log file.
- **Help** has new entries: UI add-ons that look broken after a swap in combat, maximised windows, the AddOn labels and
  "WoWBoxer does not open".
- **Ko-fi card:** the button is now called **I've already supported WoWBoxer** and has no hover text any more. It still hides
  the card for 14 days or 10 starts.
- A client that keeps a slightly larger size of its own (Forever's smallest width) gets one short note instead of several
  warnings.

Thanks to ali_wil42, NatroN, Tore Andre and Twiks for the reports.

## Details – v0.7.7
- **Maximised by the user** = Windows' own maximise on a window with a title bar (`IsZoomed` + `WS_CAPTION`). While it is
  maximised, the "on top" guard, the slot keeper, swaps of other windows and layout edits skip it; a swap or layout that
  moves its own slot, Re-arrange and Start restore it. After it is restored it is placed again for 5 s. A client that
  maximises itself in its first 10 s, or before it was ever in its slot, is still placed, and the guard for full-size
  on-top windows the game resized (v0.7.6) is unchanged. Tests: `MaximizedWindowTests`.
- **Swap in combat and UI add-ons** (checked, no code change): a swap changes a window's size, place and "on top", and
  nothing else – no UI Scale, no CVar, no Config.wtf; Auto-fit never runs on a swap.
- **AddOn states** (`AddonAdvice`): `bridge.barFit` missing = AddOn older than 1.3.0 (stable 1.2.0 writes `bridge` without
  it), `false` + `barMode` `"paused"` / `"addon"` = paused / another bar add-on
  owns the bars, any other `false` = off. When no WoW account is picked
  for a window, the first account that misses something decides.
- **Second start** (`SingleInstance`): the second copy waits for an answer from the first (10 s) and lets it come to the
  front; the lock and events are open to the same Windows user, as administrator or not; a first copy that is just
  closing is waited for, and the new one takes over.
- **Start-up errors**: an error before the main window is up is no longer swallowed (that left a copy without a window
  running in the tray). Tests: `SingleInstanceTests`.

## v0.7.6 – Layout hotkeys, no window stuck on top, the main in the main slot (2026-12-14)
Fixes for what you reported in #help, and a new way to switch layouts:

- **Layout hotkeys** (off by default – Settings › Advanced). Ctrl+Alt+Shift+F1 … F10 picks Layout 1 … 10, and
  Ctrl+Alt+Shift+Up / Down the next or previous one. Choose a layout and your own keys for each slot. A switch does
  exactly what picking the layout in WoWBoxer does: it only moves and resizes windows, the active window stays active,
  and nothing is sent to the game.
- **No window stuck on top any more.** A follower that should float on top is never left on top while the game has made
  it much bigger than its slot – it goes behind the main window. Lower the client count and the clients without a slot
  are shown as "Not in use" and go behind the main window (or are minimised). **Release on top** in the tray takes every
  window off "on top" in one click.
- **The first client you start gets window 1 – every time**, however fast each one loads, and WoWBoxer remembers who
  sits where, also after a restart or an update. Each new login screen shows its window number for 10 seconds.
  **Identify** is now a button in Your squad.
- **Small windows on top of the main stay in the squad** (they used to drop out and say "Awaiting"), and **WoWBoxer's own
  window always opens inside the screen**, also on a small laptop.
- **Fewer resizes at start:** a client that keeps its own size is left alone after a few tries. The UI Scale note on the
  map can now be closed.
- **The Ko-fi card is calmer.** It waits until your squad has come up once. Already a supporter? **I already support
  WoWBoxer** (on the card or in Settings › Windows) hides it for 14 days or 10 starts. Nothing is sent anywhere.
- Fixed: a few dashes and the ✕ in Settings showed as garbled characters.
- Fixed: switching to Overlays no longer logs "on top was lost" for followers that are still shrinking into their slots.

Thanks to Rosenthau, HammerManC, afkgamer, DiddyBabysitting and NatroN for the reports and ideas in #help.

## Details – Layout hotkeys (v0.7.6)
- **Layout hotkeys** (Settings › Advanced, their own switch, off by default; owner's decision 2026-12-08). Switch to
  another layout with a global hotkey, the same way the swap hotkeys swap clients: **Ctrl+Alt+Shift+F1 … F10** for
  Layout 1 … 10, **Ctrl+Alt+Shift+Up / Down** for the next / previous layout. Each Layout slot has a dropdown with the
  presets and your saved layouts (out of the box: 1 Main + side, 2 Overlays, 3 Grid); Next / Previous go through the
  slots that have one, in slot order. A switch does exactly what picking the layout in WoWBoxer does – client 1 to slot
  1 and so on, the main slot rule, Not in use, on top as the layout says – and only moves and resizes windows: the
  active window stays active, nothing is sent to the game, no dialog opens (an unsaved custom arrangement is kept as a
  draft). One switch at a time; a press during a switch remembers only the newest. Swaps start fresh from the new
  layout. One line in the status bar and Activity: `Layout: Overlays (Ctrl+Alt+Shift+F2)`.
- Same editor as the swap hotkeys: your own combination for every action, Clear, Default, Apply / Discard, the same
  warnings (NVIDIA, AMD, Alt+Tab …), plus a check against the swap hotkeys (the swap hotkey wins while both are on) and
  between the layout hotkeys. Two copies of WoWBoxer (Dev and the normal app) share them the same way as the swap
  hotkeys (Take over).
- Tray: the layout in use and **Disable layout hotkeys**, while they are on. A saved layout that is renamed keeps its
  Layout slot; a deleted one leaves the slot empty.
- For scripts and tests: `WoWBoxer.exe --layout next|previous|1…10` asks the running copy for a layout hotkey action.

## Details – Fixes from #help: no window stuck on top, the main in the main slot (v0.7.6)
Fixes for the #help reports of 30 Nov and 8 Dec (PR #24), on top of v0.7.5.

- **An "always on top" window is never left larger than its slot.** (Rosenthau, "Window resize bugging out": with the
  Overlays / picture-in-picture layout the small on-top window sometimes ended at full size and covered everything –
  only Alt+F4 helped). While a follower whose slot is on top is much larger than its slot (more than 25 % wider or
  taller – the game put it back to its own window size), WoWBoxer does not keep it on top: it takes it off "on top" and
  puts it right behind the main window, and says so once in Activity. When it has its slot's size again, it is on top
  again. A client that keeps a slightly larger size of its own (Forever keeping 4:3) still floats as before.
- **The first client you start gets window 1 – every time.** (Rosenthau, "Which game window is which": the main sometimes
  landed in the small window). A new window used to take the first free slot the moment it *appeared*, so a client that
  loaded faster could take the main slot. Now a new window waits (at most 90 s) while a client of the squad that was
  started before it has no window yet. "Your squad" says so while one waits.
- **Clients you don't use now are never left on top.** (Found by the owner while testing: with Overlays and 3 clients,
  lowering the client count to 1 left both followers floating on top of the main; with 2, the third stayed on top of
  another window). When there are fewer slots than open clients – the client count lowered, another layout – the
  highest numbers have no slot. They are taken off "always on top" at once and put behind the main window (or
  minimised: Settings › Windows › "Clients not in use"); the slot keeper, the "on top" guard and window swap never put
  them on top again. Your squad lists them greyed as "Not in use" with their number, and the map says "2 clients not in
  use". When the count goes up again, they get their slots back in number order – with their slot's "on top". (Before,
  they were "left where they are" – and kept "always on top".) A client you minimise yourself now keeps its slot too –
  before, WoWBoxer took a minimised window for a closed one.
- **The WoWBoxer Offhand companion is switched off for now.** (Owner, 2 Dec.) Its checkbox is gone; a layout that had it
  on is placed with the main window on its own monitor again, and WoWBoxer removes the WoWBoxerTopology data add-on it
  wrote. The code stays in the repo behind a build switch – the plan is to work with the official Offhand add-on
  instead (docs/offhand.md).
- **Fewer resizes at start: WoWBoxer gives up after a few tries instead of fighting.** A window that was out of place 6
  times in one placing round (after its first 10 loading seconds), in any pattern – also flipping between the slot and
  the game's own size – is left alone, with one plain message: which size the game keeps, that it is not kept on top
  when it is too big, and what to do ("Press Re-arrange once the client has loaded; if it jumps back again, set Display
  Mode = Windowed"). Before, only "the same other size 3 times in a row" counted, so a window that flipped back and
  forth was resized every second for 30 s.
- **Release on top** in the tray menu: one click takes every WoW window off "always on top" (the way out when a window
  covers the others). Click it again – or Re-arrange, Start, another layout – to put "on top" back.
- **Who sits where survives a WoWBoxer restart or update.** WoWBoxer remembers each running client (its process and
  start time – nothing is read from the game) with its slot, also after you drag the rows; a restarted WoWBoxer puts each
  one back in the same slot. Where a window happens to sit now counts only for clients that were open before WoWBoxer
  started, never for a new one.
- **Each new login screen shows its window number for 10 s** – role and the WoW account you picked for that slot
  (▾ in Your squad): "1 · Main – log in as WOW1". A click-through label; nothing is sent to the game. Settings › Windows ›
  "Show the window number on each new login screen" (on by default).
- **Identify** is now a button in the "Your squad" header (it was only in ▾, Settings and Help; still Ctrl+I and in the
  tray). The squad's ? explains launch order and dragging.
- **The UI Scale note on the map can be closed** (afkgamer: "the UI size message won't go away" – it had no way to
  close it). Its ✕ hides it until it has something new to say, also after a restart; Activity keeps the details. It no
  longer sits on top of the main-slot hint either.
- **Small windows on top of the main stay in the squad.** (HammerManC, #help 8 Dec: 5 clients, a custom layout with 4
  small windows on top of the main – the clients went "Awaiting" and could not be moved.) A WoW window smaller than
  300×200 was not counted as a game window, so a client placed in a small slot dropped out of the squad and its slot
  waited for a window that was already there. Now any WoW window from 100×75 counts – below the smallest slot the editor
  allows (160 px). A layout with 4 followers on the right (larger slots) was never affected.
- **WoWBoxer's own window always opens inside the screen.** (Rosenthau, #help "Window offset after install": on a new
  laptop the title bar and menu were above the screen.) The window opens at 1440×900; on a smaller or highly scaled
  screen (a 1366×768 laptop at 125 % has about 1093×582) it is now made smaller and moved so the whole window, title
  bar first, is on its monitor – also when it is shown from the tray or a monitor changes.
- **Help › Common problems:** "A client will not move to the other monitor" (`/console gxRestart` in that client, then
  Re-arrange – found by DiddyBabysitting), "Hover to activate stops working while CurseForge is open" (Warfen), and
  "Hovering into a window takes up to a second". While hover to activate is on and CurseForge (or Overwolf) is open,
  Activity says once what was reported. WoWBoxer only reads the process list for that.

## Details – WoWBoxer Dev updates itself (v0.7.6; test build only)
- `tools/dev-build.ps1` publishes every dev build to a local Velopack feed on this PC
  (`%LOCALAPPDATA%\WoWBoxer\Dev\feed`). An open **WoWBoxer Dev** checks it at start and every 30 s and offers the new
  build with the normal flow (Update now / Later → restart → What's new) – only while its window is active, never over
  the game. It never looks on GitHub; the normal app and betas are unchanged.

## Details – Ko-fi: "I already support WoWBoxer" (v0.7.6)
- **Support WoWBoxer on Ko-fi** – a heart next to Discord and YouTube, and a calm reminder card you can hide with
  "I already support WoWBoxer" (it re-asks later); nothing is sent anywhere.
  - The card in Setup now shows only once your squad has come up complete at least once (never during the first run
    or before you have really used WoWBoxer), then once each time WoWBoxer opens, when nothing is being opened or placed.
  - New on the card: **I already support WoWBoxer** hides it for 14 days or 10 starts, whichever comes first, and then
    it asks again. **Not now**, the ✕ and Esc close it until the next start. **Buy me a coffee** and **Continue in
    browser** open Ko-fi and close the card for this start – a click is not taken as support, so it comes back next
    time. There is no "never show again".
  - Settings › Windows: **I support WoWBoxer – hide the reminder for a while** does the same as the card's link and
    says when it will ask again.
  - The settings file keeps a few plain values for this (`appOpenCount`, `squadStarted`, `supporterAckAt`,
    `supporterAckAtOpen`, plus `supporterHideDays` = 14 and `supporterHideOpens` = 10). Nothing leaves the PC.
  - For testing: the hidden `--support-card` shows the card at that start anyway (WoWBoxer Dev and `--demo` only).
- Fixed: some dashes, dots and the ✕ in Settings showed as garbled characters (an earlier edit had double-encoded them).

## v0.7.5 – The Ko-fi card shows at once (2026-12-10)
- **Keep WoWBoxer free and updated** is there the moment WoWBoxer opens. It no longer waits for open WoW windows to
  settle first (that took up to 30 seconds).

## v0.7.4 – The Ko-fi card shows every time WoWBoxer opens (2026-12-10)
- **Keep WoWBoxer free and updated** now shows in Setup **every time WoWBoxer opens** (once nothing is being opened or
  placed). Its ✕ (or Esc) hides it until the next start; Buy me a coffee and Continue in browser leave it on screen.
  There is no longer a week of waiting, a squad-start count or a 30/90-day pause, and nothing about it is stored in
  your settings. Settings › Windows no longer has "Show the support card again".

## v0.7.3 – Support WoWBoxer on Ko-fi, sound follows the main window, smoother swaps (2026-12-10)
Everything from the 0.7.2 and 0.7.3 betas (below), for everyone:

- **Support WoWBoxer on Ko-fi** – a Support button in the title bar, a heart next to Discord and YouTube, a Support block
  in About, and a friendly card after a week of use. Ko-fi opens right inside WoWBoxer or in your browser; nothing is
  sent anywhere and Ko-fi handles any payment.
- **Sound follows the main window** (off by default): only the client in the main slot plays; the others are muted or
  turned down with the **Followers** slider. Only Windows' volume mixer changes – nothing is sent to the game.
- **Window swap, smoother:** one swap at a time, both windows placed together and held for 5 seconds, and a client that
  keeps its own size is left alone (fixes swapping on Forever).
- **Action bars:** WoWBoxer never lowers UI Scale for a client whose WoWBoxer AddOn fits its bars, and puts your own UI
  Scale back; without the AddOn, Auto-fit stops at UI Scale 0.75.
- **Use fewer resources in the tray** (Settings › Advanced), a safer window identity check, the same preset sizes in every
  build, swap hotkeys that say which WoWBoxer holds them, and saves that can never leave an empty file.
- The WoWBoxer Offhand companion from beta 1 is **switched off** in this release (owner's decision, 2 Dec); a saved layout
  whose main covered two monitors is placed on its own monitor.

## v0.7.3-beta.4 – Support WoWBoxer on Ko-fi (unreleased)
**Beta channel only.** Everything from v0.7.3-beta.3 (below), plus:

- **Support WoWBoxer on Ko-fi** – a red **Support** button in the title bar, a red heart next to Discord and YouTube,
  a Support block in About, and one friendly card after a week of use; nothing is sent anywhere.
  - A click opens **Ko-fi inside WoWBoxer**: Ko-fi's own donation page (pick your coffees, pay by card or PayPal)
    in a small WoWBoxer window (Microsoft Edge WebView2). **Continue in browser** opens the same page in
    your default browser instead. Ko-fi handles the payment; WoWBoxer never sees it. Without WebView2 the window offers
    the browser.
  - The card "Keep WoWBoxer free and updated" has a dark inside and a red outline that glows and pulses slowly while it is on screen. It shows as a
    banner above Setup's footer when the app has been installed for 7 days **and** a squad has come up complete 5 times
    – only while nothing is being opened or placed, never as a pop-up, and it never takes focus.
    It stays on screen until you close it with the **✕** at its top right (or Esc): then it rests for 30 days, or 90
    days after **Buy me a coffee** / **Continue in browser**. There is no "don't show again".
  - `links.json` may carry `"kofi"` (https on ko-fi.com only); the compiled-in link is used without it.
  - For testing, WoWBoxer Dev always shows the card at start (and `--demo --support-card`); the website's screenshot
    set has the card (`support-card.png`).

## v0.7.3-beta.3 – Follower volume slider; same preset sizes everywhere; swap hotkeys between installs (unreleased)
**Beta channel only.** Everything from v0.7.3-beta.2 (below), plus:

- **Follower volume** for "Sound follows the main window": turning it on slides a **Followers** slider open right
  under the toggle – on Setup and in Settings › Sound, the same value in both. 0–100 % of each follower client's own
  (saved) level in Windows' volume mixer: **0 % = muted** (the default the first time), 100 % = their own level; the
  client in the main slot always plays at its own level. It applies while you drag (at most every 100 ms) and again
  after every swap, Re-arrange, new or closed window; WoWBoxer remembers your value. It shows "Followers: 0 % – muted"
  / "Followers: 35 %" and has a **Reset** (back to 0 %). The old "Other clients at" slider in Settings is merged into it.
  Turning the feature off, quitting and uninstalling still put every client's own level and mute back. Only Windows'
  volume mixer changes – nothing is sent to the game.
- Sound fix (found in the live test): when WoWBoxer first saw a client exe while one of its clients was muted (for
  example by another WoWBoxer), it could keep "muted" as that exe's own state – and turning the feature off then muted
  every client. The own level now comes from a client that is not muted (muted only when all of them are).
- **Same preset, same sizes in the Dev build and the normal app.** Checked on the owner's PC (2026-11-30): both builds
  compute every preset (Main + side, Overlays, Grid, 2 monitors, 1–10 clients) pixel for pixel the same; the difference
  he saw came from the layouts' own window rules – the Dev build's layout had Narrowest window shape **5:4** (main
  1690 px, followers 870 px), the normal app's **4:3** (main 1632 px, followers 928 px). Now:
  - every new layout gets the same rules (`LayoutOptions.Defaults`: 4:3, windows above the taskbar, title bars kept),
    also a captured one and the map's fallback (they used 5:4 before);
  - Settings › Window rules shows **"Settings differ from the defaults: …"** when a layout's rules are not the defaults,
    with **Use the defaults**;
  - changing Narrowest window shape or Cover the taskbar area on a layout that is still its preset rebuilds the preset
    with the new rule (as Remove title bars already did), so it looks exactly like a new layout with that rule;
  - a unit test pins every default preset's rectangles on the owner's monitors (`DefaultPresetGeometry.txt`).
- **Swap hotkeys between two WoWBoxers** (the owner's Settings showed "0 hotkeys active · 13 not available – used by
  another program" while the Dev build and the normal app were both open):
  - a hotkey held by another WoWBoxer now says so: "Used by WoWBoxer Dev (running) – close it or turn its swap hotkeys
    off, or press Take over"; for a version before this one, "Probably used by WoWBoxer 0.7.3-beta.2 (running) …";
    "Used by another program" only when no other WoWBoxer is running (Windows does not say which program it is);
  - **Take over** asks the other WoWBoxer to release them (a notice to its hidden hotkey window – nothing is closed);
    that one shows **Take back**, and gets them back by itself when the taker quits or lets go;
  - when the other WoWBoxer quits or turns its hotkeys off, the refused hotkeys are registered at once (a notice from
    it, else a retry every 5 s) – no need to toggle the switch;
  - the default hotkeys stay Ctrl+Alt+Shift + Right/Left, 1…0, Backspace in every build (the Dev build too).
- **Saving can no longer leave an empty file.** On the owner's PC a layout and its draft saved at 01:22 one night were
  1202 bytes of zeros afterwards (the PC went off or crashed while saving), and the app skipped them as "broken".
  Layouts, drafts and settings are now written to a temporary file, flushed to the disk and only then renamed over the
  old one – a power cut leaves the old file or the new one. A zero-filled layout file is named as such ("the PC went off
  or crashed while it was being saved – delete it").

## v0.7.3-beta.2 – Ideas from #21: fewer resources in the tray, safer window identity (unreleased)
**Beta channel only.** Everything from v0.7.3-beta.1 (below), plus:

From Iceskull7's pull request #21 (thank you!):
- **Use fewer resources in the tray** (Settings › Advanced, off by default): while WoWBoxer sits in the tray it looks for
  new WoW clients every 5 seconds instead of every second (at once while clients are opening or a window is still
  settling), and it skips texts nobody sees. Hover, sound, swap hotkeys and "on top" keep working; opening the window or
  the tray menu brings everything up to date at once. The "waiting" dot no longer pulses while the window is hidden.
- **A reused window handle is never mistaken for a client.** Each window is remembered with its process and that
  process's start time; Re-arrange, "on top" and "give title bars back" only touch a handle that still belongs to it.
- One slot-keeper step at a time, also next to a live re-arrange (they share one lock now).
- Placing can leave a window that holds a slot alone (for windows placed by something else); the Diagnose test move
  skips it too.
- The – button says what it does ("Minimise to the tray – your layout, hover, sound and swap hotkeys keep working") and
  has an automation id; the interactive demo (`--demo`) has the tray too.

## v0.7.3-beta.1 – The WoWBoxer Offhand companion (unreleased)
**Beta channel only.** Everything from v0.7.2 (below), plus:

New, off by default (owner, 2026-11-11) – **the WoWBoxer Offhand companion**, marked **Alpha** in the app (owner,
2026-11-30: it works, but gets little further work for now):
- **Use the WoWBoxer Offhand companion** (a checkbox under the layout: Main + side, Overlays and Custom; 2–5 clients,
  2+ monitors): your squad's bags, quests, gold and XP on another monitor, shown by the WoWBoxer Team Screen add-on in
  the leader's client. The client count shows **+1** for it. With 3+ monitors you pick which one it is on.
- Ticking it checks that the Team Screen add-on is installed for the game (a version with "keep the game on monitor
  1") and offers to get it when it is not.
- How it works: the leader's window (the main slot) also covers the companion monitor; the add-on keeps the game
  world and Blizzard's UI on monitor 1 and fills the other monitor with the companion. (Stretching alone made the game
  draw across both monitors – owner's test, 2026-11-11.) The followers stay where the layout puts them, on top. A
  window swap moves the companion with the main slot. WoWBoxer only moves and resizes windows – nothing is sent to the
  game.
- WoWBoxer writes the data-only add-on **WoWBoxerTopology** (`.toc` + one Lua line, schema 1, numbers only: the
  stretched window's size, the companion monitor and monitor 1 inside it) into `Interface\AddOns` of every installed
  client; the game reads it at login or `/reload`. Without the companion the folder is removed again; a folder of that
  name that WoWBoxer did not write is never touched.
- `wbx arrange --span-main` (a preset, or `--profile` / `--code` with a saved layout) does the same from the command
  line.

## v0.7.2-beta.2 – Action bars: the WoWBoxer AddOn fits them, WoWBoxer leaves UI Scale alone (unreleased)
**Beta channel only.** Everything from v0.7.2-beta.1 (below), plus:

Fixed (owner, 2026-11-12: one shared UI Scale can't fit every layout – it never goes below 0.64 – and Auto-fit's UI
Scale now worked against the WoWBoxer AddOn, which lays out the bars in each window itself since AddOn 1.3.0):
- **WoWBoxer never lowers UI Scale for a client whose AddOn fits its bars.** The AddOn says so in its saved data
  (`bridge.barFit`); WoWBoxer reads it when the clients close.
- **Your own UI Scale comes back.** When the AddOn fits the bars in every window of the layout, WoWBoxer puts the UI Scale
  lines of its Config.wtf backup (from before it first changed the file) back – only while every client of that install
  is closed, and it tells you once (Activity and the note on the map). If WoWBoxer later has to lower it again (the AddOn
  gone or its fit turned off), it may put it back again later.
- **Without the AddOn, Auto-fit and Fix action bar stop at UI Scale 0.75** (it was 0.64: a UI that small is hard to read
  and still can't fit every window). Windows that would need less show **"Needs the AddOn"** on the map, and the window's
  panel, the layout line and Activity say: "Install the WoWBoxer AddOn – it fits the bars in each window." (or, when the
  AddOn is there with its fit off: turn on Setup › Fit action bars.)
- **The action-bar dot uses the AddOn's real result** when there is one ("AddOn fits bars", or "Bars cut" when the AddOn
  found no way in that very window size), and the estimate otherwise.
- Checked: WoWBoxer changes no other WoW setting by itself. It writes Config.wtf in only two places – the UI Scale lines
  (Auto-fit, Fix action bar, UI Scale off) and Sound in Background (only on your click) – both only while every client
  of that install is closed, with a backup.

Also new:
- Help: **Report a problem now opens the new #help forum** on the WoWBoxer Discord (invite `discord.gg/VRqjjftwdg`):
  "Paste with Ctrl+V into a new post in #help and press Enter." The old #setup-help invite still lands on a signpost.
- Releases are announced in the WoWBoxer Discord (#announcements for stable, #beta for betas).

## v0.7.2-beta.1 – Window swap fixed on Forever, sound follows the main window (unreleased)
**Beta channel only.**

Fixed (owner, 2026-11-10: with 3 Forever clients, swaps made the windows go back and forth and the main window ended up
at the wrong size):
- **One swap at a time.** A swap hotkey pressed while the windows of the last swap are still moving waits until they have
  landed (at most 2 wait; more presses are skipped with a note in the status bar), so fast presses no longer pull the
  windows two ways at once.
- **Both windows of a swap are placed together and kept there for 5 seconds** (the game's own resize right after a move),
  not for 30 seconds like a window that is still loading.
- **A client that keeps its own size is left alone.** When the game puts a window back to the same other size 3 times in
  a row, WoWBoxer stops resizing it and says once, in plain words, which size the game keeps and what to change – instead
  of resizing it every second and making it flip between two sizes. Each swap or Re-arrange tries again.
- `wbx swaptest --rounds N` tests window swap on the open clients (hotkey swaps, drag-swaps and fast presses, watched
  every 20 ms) and puts every window back.

New, off by default (owner, 2026-11-10):
- **Sound follows the main window**: only the WoW client in the main slot plays; the other clients are muted, or play
  quietly at "Other clients at" % of their own level. Turn it on with the new speaker in Your squad (Setup) or in
  Settings › Sound. It follows every swap hotkey, a drag-swap on the map, Re-arrange, and windows that open or close –
  at once. "Follow the active window instead" lets the window that has your keys play; layouts without a main window
  (Grid) always work that way.
- Works through **Windows' volume mixer only** (per program, like Windows' own Volume mixer): nothing is sent to the
  game, and Discord, music and every other program keep their sound. Clients that only start playing later, clients
  that restart, and several output devices are handled.
- Each client's **own volume is kept** and put back when you turn it off, when WoWBoxer closes and when you uninstall
  it. A client that was closed while muted gets its level back the next time it plays (Windows remembers a program's
  level per exe).
- WoWBoxer reads WoW's **Sound in Background** (Config.wtf) and says so when it is off – otherwise the main window goes
  quiet while you hover another one. While every client of that install is closed, "Turn on Sound in Background" sets
  it for you (a backup of Config.wtf is kept). It also tells you when sound is off in WoW altogether.
- Guide: new chapter "Sound follows the main window". `wbx audio` lists the WoW clients in the volume mixer;
  `wbx audio --rounds 10` tests the feature against the real mixer and puts every level back.

## v0.7.1 – Window swap keeps its main slot, Auto-fit fits every bar, fixes from #help (2026-11-10)
Everything from v0.7.1-beta.1 and v0.7.1-beta.2 (below), now for everyone, plus these fixes for problems players
reported in #help (released straight to stable on the owner's decision):
- **WowUp (and other programs whose name starts with "Wow") are never a WoW client.** Only Blizzard's game exe names
  count (Wow, WowClassic, their -64 / PTR / beta versions); an exe with a new name still counts when it sits in a
  World of Warcraft game folder. Settings refuses a WoW client path that is not a game, and a saved one is ignored.
- **A layout keeps its monitor.** Monitors are recognised by place and size first, then by Windows' device ID
  (Windows can swap the IDs of two monitors of the same model after sleep or a restart). Moving a Custom layout to other
  monitors keeps every window's place. While a monitor of the layout is off, the app uses 1 monitor without saving that:
  your saved layout comes back by itself when the monitor does.
- **Windows no longer flip in front of each other without stopping** when another program keeps changing "on top"
  (PowerToys Always On Top, a pin tool, a second WoWBoxer): after 6 corrections in 10 seconds WoWBoxer leaves that
  window alone and says why in Activity; Start or Re-arrange tries again. More than 8 swap hotkeys in 2 seconds pause
  swapping for 5 seconds (a stuck key or a keyboard macro).
- Help: "Shift, Ctrl or Alt does nothing after moving to another window" – release it and press it again there; the new
  window did not see the key go down.

## v0.7.1-beta.2 – Auto-fit fits every action bar, also on Forever (2026-11-10)
**Beta channel only.** Everything from v0.7.1-beta.1, plus:
Owner bug (2026-11-06): with action bars 2 and 3 on, buttons were missing in the small windows. Auto-fit only made room
for Classic Era's main bar, and it never ran on Forever.
- **Auto-fit now fits every bar you have on**: bars 1–3, the right bars and the bag and menu buttons, on **Classic Era
  and Forever**. Which bars are on comes from each character's settings (`enableMultiActionBars` in its
  config-cache.wtf). Where they are comes from the WoWBoxer AddOn's measurement when there is one (Edit Mode on
  Forever), otherwise from each game's default layout.
- **Forever:** bars 2 and 3 sit side by side above bar 1, so bars 1–3 and the bags need about 1190 UI units. A
  870×696 follower draws its UI at scale 1.00 (960 units wide), so the game pushed bar 3 onto bar 2 and the bags off
  the edge. Auto-fit sets one UI Scale for the install: 0.77 for the owner's Main + side layout. **Classic Era:** bars
  2 and 3 sit inside the main bar and the right bars above it, so nothing changes there (0.93 stays 0.93).
- If even the smallest UI Scale (0.64) can't fit them, the card says so in plain words: make that window larger or
  turn off a bar. The backup and the notice are as before.
- The map, the window details and **Shorten this window instead** use the same check ("All bars fit" / "Bars cut").
- `wbx bars` shows, per account, which bars are on, where they come from, and the UI Scale that fits them (reads
  files only).
- **Auto-fit says why when it does not write** (owner, 2026-11-10: Forever never got its UI Scale, and nothing said
  why). It now checks again when the squad switches to another game (the app had last been used with Classic Era, so it
  checked that one at start), and every decision not to write is one line in Activity: Auto-fit off, game not known,
  already fits, or clients of that game running (it then writes when the last one closes, and the map says so).
- The bag and menu buttons now count as covered when they lie on bar 1 in the same row (the game pushes them there in a
  narrow window).

## v0.7.1-beta.1 – Window swap keeps its main slot (2026-11-04)
**Beta channel only.** Fixes from the owner's beta test of v0.7.0: the swap hotkeys fired, but each press only logged
"click the crown on a window to make it the main slot". A drag-swap had turned "Trio" (Main + side) into Custom, and
the main slot was lost.
- **The main slot is carried over** when a preset turns into Custom (moving a window, a drag-swap, the Custom card). It
  follows the large place: after a drag-swap, the client now in the large window is in the main slot.
- **Custom without a crown uses its clearly largest window** (at least 10 % larger than the next one), per party. It
  only asks when the windows are about the same size. Grid still asks.
- **No main slot? You see it:** a swap hotkey shows a short notice in the status bar and the crowns on the map pulse.
  No pop-up, no focus change. It is written to the log once, not on every press.
- The crown and **IN MAIN SLOT** in the squad list now show whenever swap hotkeys are on, not only while swapped.
- Choosing another preset brings that preset's own main slot back instead of an old crown.
- **Same size** in Advanced editing is now **Ctrl+Shift+M**. Alt+Z is taken by the NVIDIA overlay on every PC that has
  it. The hotkey editor also warns about the default NVIDIA / AMD overlay shortcuts (Alt+Z, Alt+R, Alt+F1–F3,
  Alt+F9/F10, Ctrl+Shift+E/S/O/I).

## v0.7.0 – Window swap, Advanced editing, Custom layouts (2026-11-03)
Everything tested on the beta channel as v0.7.0-beta.1 – beta.4, now for everyone. The app code is that of
v0.7.0-beta.4. (Update channels and the beta channel itself came in v0.6.1.)
- **Window swap hotkeys** (Settings › Advanced, off by default): move a client's window into the main slot – the one
  there takes its old place. Ctrl+Alt+Shift+Right / Left (next / previous), +1…0 (that client), +Backspace (home);
  all editable, applied with **Apply hotkeys**. The hotkey goes to WoWBoxer, never to the game; a swap only moves
  windows and never changes which window has the keys. Moves windows only – nothing is sent to the game. Blizzard has
  not ruled on window-swap tools; use at your own judgement.
- **Remove title bars works properly** – contributed by [Limerobin](https://github.com/Limerobin) (PR #1): borderless
  windows are exactly the game area, Main + side fills its column without gaps; new switch on Setup. Still off by
  default.
- **Advanced editing** on Your screens: select several windows (Ctrl/Shift+click, drag a box, Ctrl+A), move them
  together, match size (Alt+Z), align, distribute, fill a row or column, **fill the empty space, the selection's span
  or a drawn area** (row / column / grid, live preview with each window's action-bar verdict), Fit 4:3, snap, grid,
  lock aspect, exact X/Y/W/H, Undo/Redo (Ctrl+Z / Ctrl+Y).
- **Custom** (was "Free for all"): your own layout. Choosing it keeps what is on the map; moving a window of any preset
  switches to Custom; every change is kept as a draft; leaving with unsaved changes asks once (Save as… / Keep as
  draft / Discard). Old layouts and codes are migrated.
- **Paste a layout code** fixed: long codes stay inside the dialog, Paste button, live check, Enter = OK.
- Squad rows have an optional Role (tank / healer / damage); Guide chapters "Swap windows (advanced)" and "Build your
  own layout (Custom)".

## v0.7.0-beta.4 – Fill a custom area (2026-11-03)
**Beta channel only.** Everything from v0.7.0-beta.3, plus three ways in Advanced editing to fill an area of your
choice with the selected windows (next to Fill row / Fill column for the whole monitor):
- **Fill empty space:** tiles the selection into the largest free rectangle – the part of the monitor not covered by
  the windows you did not select (window 1 on the left half → four selected windows fill the right half). With
  several free areas it takes the one the selection is mostly in.
- **Fill selection span:** equal windows from the first window's left/top edge to the last one's right/bottom edge
  (PowerPoint-style, within the selection).
- **Fill area…:** drag a rectangle on the map (over windows too) or type it in px or % of the monitor.
- For all three: **Row / Column / Grid** (rows × columns automatic – cells as close to 4:3 as possible – or set),
  the gap, and the order (current left-to-right / top-to-bottom, or by client number). Each one is a **live
  preview** first: the area is highlighted and every window shows where it goes and its action-bar verdict there;
  **Apply** makes it one undo step, **Cancel** or Esc leaves everything as it was.
- Tests: free-space detection (1–3 monitors, taskbar on/off, overlapping windows and windows sticking out), the three
  fill modes, grid sizes, order and typed areas.

## v0.7.0-beta.3 – Advanced editing and Custom layouts (2026-11-03)
**Beta channel only.** Everything from v0.7.0-beta.2, plus:
- **Advanced editing** on "Your screens": a toggle on the map's header opens a slim toolbar above the map (icons with
  tooltips and shortcuts). Click selects a window, Ctrl/Shift+click adds or removes, dragging on the empty map draws
  a box that selects across monitors, Ctrl+A selects all, Esc clears. Dragging any selected window moves the whole
  group; arrow keys nudge it 1 px (Shift: 10 px). The first window picked is the **reference** (gold outline):
  - **Match size:** same width, same height, same size (**Alt+Z**) – every window keeps its top-left corner.
  - **Align** left, centre, right, top, middle, bottom – to the reference, or to the monitor with one window.
  - **Distribute** horizontally / vertically with equal gaps; **Fill row / Fill column** makes the windows the same
    size and fills the monitor's usable width or height edge to edge in their order (optional gap, 0 by default).
  - **Fit 4:3**, **Swap when dropped on another window** (off inside Advanced editing, so windows can sit next to or
    over each other; always on outside it), **Snap**, **Show grid** (twelfths of each monitor), **Lock aspect ratio**.
  - X / Y / W / H for the selection (blank where they differ). **Undo / Redo** (Ctrl+Z / Ctrl+Y) for every step.
  - The real windows follow when a drag or an operation ends, not on every mouse move. Shortcuts work only inside the app.
- **"Free for all" is now "Custom"** – a sandbox. Choosing Custom keeps what is on the map (or brings this layout's
  last custom draft back); moving or resizing a window of any preset switches to Custom from exactly that
  arrangement; every change is kept as a draft (survives restarts). Leaving Custom with unsaved changes asks once:
  **Save as…** / **Keep as draft** / **Discard** – the only question. Old layouts and share codes saying "free" are
  read as Custom and saved again in the new form.
- **Fixed: Paste a layout code.** Long codes no longer push OK and Cancel off the screen: fixed width, the code wraps
  in a box that scrolls, a **Paste** button, a live check ("Valid WBX1 code · 3 clients · Main + side" or a clear
  error), Enter = OK when the code is valid.
- Guide: new chapter **Build your own layout (Custom)**. Website screenshots: a new "Advanced editing" picture.
- Tests: selection, match size, align, distribute, fill (1–3 monitors, mixed DPI, taskbar on/off), Custom drafts,
  the leave question, migration and code checking. `tools/edit-sweep.ps1` (UI Automation of the toolbar, Custom and
  the import dialog in demo mode) and `tools/edit-real-check.ps1` (Fill row and Undo on real Classic Era clients).

## v0.7.0-beta.2 – Remove title bars, fixed (thanks to Limerobin) (2026-11-02)
**Beta channel only.** Everything from v0.7.0-beta.1 (window swap hotkeys), plus:
- **Remove title bars works properly now – contributed by [Limerobin](https://github.com/Limerobin) (PR #1).** Borderless
  windows get real popup chrome (`WS_POPUP`, the window is exactly the game area, a 1 px nudge so WoW rereads its mouse
  bounds), and Main + side rebuilds its column for the new frame size, so the followers fill it without gaps. New
  switch on Setup (Your squad, above Hover to activate), the same option as Settings › Window rules. Still **off by
  default**. Tested on three Classic Era clients (character screen): client area = window, no gaps, title bars come
  back when switched off and with "Give title bars back", nothing else changes. Please check the action bar, minimap
  and mouse in game.
- Our additions to it: while the app is stopped the switch leaves the windows alone (they change at Start); a layout
  whose windows were moved by hand keeps them (only an unchanged preset is rebuilt); a swap goes back home first.
- `tools/borderless-check.ps1`: the real-client test (exact window state saved and put back). Win32 unit tests
  (`tests/WoWBoxer.Layouts.Win32.Tests`). CI's start-up check waits up to 30 s.

## v0.7.0-beta.1 – Window swap hotkeys (beta) (2026-11-02)
**Beta channel only** (Settings › Updates › Update channel: Beta). Stable installs do not get this version.
- **Window swap hotkeys** (Settings › Advanced, **off by default**). Hotkeys move a client's window into the main slot;
  the client that sat there takes the chosen client's old slot. Clients keep their number, name and class; position,
  size, monitor and "always on top" belong to the slot. A swap only moves windows with the same placement code as
  always: it never changes which window has the keys (hover to activate or a click does that) and sends nothing to
  the game. Note in the app: "Moves windows only – nothing is sent to the game. Blizzard has not ruled on window-swap
  tools; use at your own judgement."
- Hotkeys (global, `RegisterHotKey` with no auto-repeat; the key press goes to WoWBoxer, never to the game), all
  editable or clearable: next / previous client to main **Ctrl+Alt+Shift+Right / Left**, client 1…10 to main
  **Ctrl+Alt+Shift+1…0**, back to home layout **Ctrl+Alt+Shift+Backspace**. The editor captures a combination
  ("press the keys"), shows clashes (another action, or another program has it) and warns about fewer than two
  modifiers and combinations Windows uses (Alt+Tab, Win+…, Alt+Shift language switch …). Changes are marked "not
  applied yet" and only take effect with **Apply hotkeys** (Discard keeps the ones in use). Settings shows how many
  are active.
- **Main slot:** the large slot in Main + side and Overlays (one per party with 6–10 clients). In Grid and Free for all
  you pick it: with swap on, every window on the map has a crown – click it ("MAIN SLOT"); a hint stays above the map
  until each party has one. Stored in the layout (`swapMainSlots`).
- Next / previous go through party 1 by default (or the party of the active window, or all clients), in number
  order, skipping clients whose window is closed and wrapping around. Your own order: ready-made "All in number
  order", "Leader ↔ each follower" and "Leader ↔ healer" (shown when a healer is known: a row's new optional
  **Role** – Tank / Healer / Damage – or a priest), or build one from client chips (click to add, drag to move).
- Your squad shows "IN MAIN SLOT" / "in slot N"; the tray has **Back to home layout** and **Disable swap hotkeys**.
  Re-arrange, another layout or turning swap off puts everyone home. "Remember swapped positions after restart" is
  off by default (the app starts in the home layout; windows are still recognised where they sit).
- `WoWBoxer.exe --swap next|previous|home|1…10` runs a swap in the open app (scripts, tests).
- Guide: new chapter **Swap windows (advanced)**. CLAUDE.md: the owner's decision (2026-11-02) recorded as the second
  exception to the hard rules.
- Tests: cycle logic (skip closed, wrap, previous, custom orders with repeats, parties), main slots per layout, hotkey
  parsing / validation / clashes, swap and reset round trips (52 new). `tools/swap-check.ps1`: end to end with the
  Dev build and three fake WoW windows (every swap lands exactly, "on top" follows the slot, the active window never
  changes, hover on and off; with `-Keys` the real hotkeys, and the fake's key log proves the main key never arrives).

## v0.6.1 – Update channels and a safer way to test (2026-11-02)
First released as **v0.6.1-beta.1** on the new Beta channel (the proof that the pipeline works); promoted to stable on
the same commit after a few quiet days.
- **Settings › Updates › Update channel: Stable or Beta.** Stable (the default) gets normal releases only. Beta also
  gets test versions (GitHub pre-releases, tags `vX.Y.Z-beta.N`) a few days early, and still gets every stable release.
  A change counts from the next update check; back to Stable never installs an older version – you keep yours until a
  newer stable one is out. Copies installed from `WoWBoxer-Beta-Setup.exe` start on Beta.
- **Settings › Experimental:** new risky features arrive here switched off, so anyone can turn one off again without
  waiting for an update. Empty for now ("Nothing to try right now").
- **WoWBoxer Dev** (`tools/dev-build.ps1 -Install`): a test build from any branch that installs next to the normal app
  – its own install folder, shortcuts, Apps entry, settings, layouts and logs, a DEV badge and a teal icon, no
  auto-update. Each app warns when the other one is open (both would place the same windows).
- The version in the title bar, About and reports now includes the pre-release part (`0.6.1-beta.1`).
- Release pipeline (`docs/release-process.md`): main is stable; work happens on `feature/*` branches with CI on every
  push and pull request; main is protected against force-push and deletion; releases are only built from commits on
  main; a beta can be promoted to stable on the same commit; after publishing, the workflow checks that
  `/releases/latest` is the newest stable release and never a beta. A manual re-run now builds the tag it names.
- `tools/channel-check`: runs the app's own update code against the real GitHub releases for a pretend install
  ("would a stable 0.6.0 get the beta?") without installing anything.
- The start-up check (`tools/smoke-start.ps1`, CI) looks at every window of the app for the main one; it failed once
  on the runner because the What's new dialog can hide the main window from `Process.MainWindowTitle`.

## v0.6.0 – Now simply called WoWBoxer (2026-10-31)
- **The app is now called "WoWBoxer"** everywhere you see it: title bar, About, welcome screen, What's new, the tray,
  Diagnose and Report a problem, the installer, the Start menu and desktop shortcuts and Windows' Apps list. Where app
  and addon need telling apart: "WoWBoxer" (the app) and "WoWBoxer AddOn".
- **The exe is `WoWBoxer.exe`** (was `WoWBoxer.Layouts.exe`). Updating from 0.5.x moves everything along: Velopack
  points every shortcut into the install folder at the new exe – the Start menu, desktop and taskbar ones and your own
  layout shortcuts, with their `--start` arguments – and "Update now" opens the renamed app with the same arguments.
  Tested with a throwaway package before release (title and exe renamed in one update).
- Unchanged, so nothing breaks: the install folder and Velopack id (`WoWBoxer.Layouts`), settings, layouts and logs
  folders, the `wbx` command line, the repository and the code's names. The old launcher
  `WoWBoxer Window Layouts.exe` stays in the install folder; it still opens the app.
- **Website screenshots, always current.** `--demo` opens the app with made-up monitors (2560×1440 + 1920×1080) and a
  made-up squad; nothing real on the PC is read or changed. `--screenshots FOLDER` renders every screen (Setup with 3
  clients, 2 monitors + Free for all, 10 clients in two parties, window details, Settings, Help, About, the tray menu,
  the welcome screen) and `tools/make-screenshots.ps1` turns them into WebP (1440 and 720 wide) plus `manifest.json`.
  The set lives in `docs/screenshots/site/`; CI renders it on every push, and every release gets `site-screenshots.zip`
  built from its own version.

## v0.5.1 – A Help tab (2026-10-30)
- **New tab: HELP** (between Settings and About; Ctrl+4 or F1). Left: *Get help* – Report a problem, and the Discord,
  YouTube and website links – and *See what the app sees* – Identify all windows, Diagnose, Open logs, Give title
  bars back. Right: *Common problems*, each with its fix (stopped app, admin rights, windows jumping back, cut-off
  action bar, Windowed (Fullscreen), wrong character, ignored windows, hover too quick, unplugged monitor, SmartScreen,
  idle disconnects).
- Settings › Tools keeps the setup tools (Identify, Close clients I started, title bars, layouts folder, welcome
  screen); Diagnose, Open logs and Report a problem moved to Help. Guide › If something looks wrong has an "Open Help"
  button; the tray's Report a problem opens Help first. About is Ctrl+5 now.

## v0.5.0 – Community links and Report a problem (2026-10-30)
- **Community links, small and always there:** Discord, YouTube and website icons in the status bar, the same with
  labels in About, and one line – "Join the WoWBoxer Discord – tips, layouts and help" – on the welcome screen and at
  the bottom of What's new. Never a pop-up, reminder or badge.
- **Links in one place:** the app reads `https://wowboxer.com/links.json` at most once a day (cached on the PC;
  format `wowboxer-links/1`, see `Core/CommunityLinks.cs`) and uses the built-in links until then or when it cannot be
  read. Only https links to Discord, YouTube and wowboxer.com are accepted. It follows the "Check for updates" switch,
  so that switch off means no network at all. docs/privacy.md explains it.
- **Report a problem** (Guide › If something looks wrong, Settings › Tools, tray menu): builds a report – version,
  Windows, layout, clients, monitors, each slot's status, action bar / UI Scale, hover setting, last 50 log lines –
  with the Windows user folder and name, WoW account and character names hidden. You see and can edit it, add "What
  happened?", and **Post in Discord** copies it as one Discord message (a code block, shortened to fit 2,000
  characters by dropping the oldest log lines), saves the full report (plus a read-only Diagnose that moves no window)
  as a .txt in the logs folder, and opens the invite to `#setup-help`: "Paste with Ctrl+V in #setup-help and press
  Enter." Nothing is ever posted by the app.
- About no longer links to the source code on GitHub (no GitHub links in the app); the README still does.
- Unit tests for the links file (overrides, broken files, unsafe links), redaction (a fake user name, accounts,
  characters, whole words only) and the Discord message size.

## v0.4.2 – The layout cards are back (2026-10-30)
- **Pick a layout with the cards again** (owner's preference): Main + side, Overlays, Grid and Free for all side by
  side, each with its live preview for the current clients and monitors – one click switches. The dropdown from v0.4.0
  is gone; the Monitors section stays right below the cards, and the chosen layout's short description under them.

## v0.4.1 – What's new fits the screen (2026-10-30)
- **What's new is smaller and scrolls.** It lists only the six newest changes (the rest is here in the CHANGELOG),
  never grows taller than the screen (at most 640 px), and the list scrolls while the title and **Continue** always stay
  in view. Before, the long list pushed Continue off the bottom of the screen (owner's report on v0.4.0). Enter or Esc
  also closes it.

## v0.4.0 – Up to 10 clients; layout and monitors as two clear choices (2026-10-30)
- **1–10 clients.** The number buttons go to 10 (two rows of five): clients 1–5 are party 1, 6–10 party 2, with
  client 6 as party 2's main. Your squad groups its rows as "Party 1" and "Party 2" above 5 clients; dragging a row into
  the other party works as before (rows, map and real windows follow).
- **Layout is a dropdown.** Section II is now one compact dropdown – Main + side, Overlays, Grid, Free for all – each
  entry with a live mini preview; the chosen layout's short description sits under it.
- **New section: Monitors** (right below the layout, only with 2+ monitors): "1 monitor", "2 monitors" … up to the
  number Windows reports, each showing which ones ("Primary + right · 2560×1440 + 1920×1080"). With fewer than all,
  "Which ones" picks them (default: the primary first, then left to right). Default: 1 monitor, the primary.
- **Your screens shows exactly the chosen monitors**, numbered 1, 2, 3 … in their real arrangement and scale, and glides
  when the layout, monitors or client count change.
- **Every layout works across the chosen monitors:**
  - *Main + side*: up to 5 clients on 1 monitor as before; on 2+ monitors the main fills monitor 1 and the followers
    spread over the others (this replaces the separate "2 monitors" layout – older layouts made with it open as Main +
    side on two monitors). 6–10 clients: one Main + side block per party – one per monitor, or the two halves of one
    monitor (side by side or stacked, whichever gives the bigger game windows; **Flip** turns it).
  - *Overlays*: main on monitor 1 with the followers floating along the bottom, or on monitor 2 ("Followers on monitor
    2"). 6–10 clients: two rows on one monitor, or one row per monitor with party 2's main under its row.
  - *Grid*: tiles spread evenly over the chosen monitors.
  - *Free for all*: new windows start spread over the chosen monitors; drag a window anywhere, also across a monitor
    border – it lands on the monitor holding its centre and snaps to each monitor's edges.
- **The action-bar verdict for the whole layout** sits under the layout ("The whole action bar fits in 7 of 10
  windows …"). With two parties on one monitor it suggests using 2 monitors.
- **Saved layouts remember their monitors** (by Windows' device ID, with place and size as a fallback when IDs change).
  When monitors are plugged in or out the list refreshes; if a monitor of the layout is gone, it goes back to 1
  monitor with a short notice (Ctrl+Z, or choose the monitors again when it is back). Share codes leave the device IDs
  out.
- **Updates:** when the app opens and you already have the newest version, the activity log now says so ("You have
  the newest version (0.4.0)."), so a quiet start is not a mystery. When a newer one is out, it asks "Update now /
  Later" as since v0.3.5 (that worked: 0.3.5 → 0.3.6 on the owner's PC; there was simply nothing newer to offer after).
- Guide › chapter 2, README and the plan explain it. CLI: `--clients` 1–10, `--preset free`.
- Unit tests: every layout × 1–3 monitors (incl. three mixed-DPI monitors numbered out of order) × 1–10 clients, plus
  parties, split, monitor matching and fallback (2,338 cases). `tools/ui-sweep.ps1` covers the new controls.
- `docs/test-plan.md`: repaired characters that an earlier edit had double-encoded ("âœ…" → "✅").

## v0.3.6 – update test (2026-10-29)
A small release to check that v0.3.5 asks "Update now / Later" when it opens. No other changes.

## v0.3.5 – Hover starts at 30 ms, off on quit; the app asks to update when it opens (2026-10-29)
- **Hover to activate starts at 30 ms.** Turning the switch on (Setup › Your squad, Settings › Switching windows, the
  tray or the Guide) now writes a 30 ms delay together with "on", whatever delay Windows had before; the slider jumps
  to 30 ms with it. The slider stays free (0–500 ms) and still applies when you let go.
- **Reset to default** next to the delay slider (Setup and Settings) sets the delay back to 30 ms at once, with a
  "Default: 30 ms" label under the slider (the mark on the slider is the same 30 ms). It is separate from "Restore my
  original Windows settings", which still puts back your own values from before you first used the switch.
- **Quitting turns hover to activate off.** Closing the app (✕, tray › Quit, signing out of Windows) switches it off
  again; the delay stays for next time. Settings › Switching windows › "Turn hover to activate off when WoWBoxer quits"
  (on by default). "Restore them when WoWBoxer quits" still puts back your own values instead.
- **The app asks to update when it opens.** If a new version is out, a box asks "Update now" or "Later". Update now
  downloads it, closes the app and opens the new version (What's new shows what changed); Later installs it when you
  quit. Before, every update was only installed on quit without a word, so the app opened one version behind. A tray
  start (no window) still installs on quit. This version still arrives the old way; from the next one on you are asked.
- Guide › Switch between windows explains the default, Reset and quitting.

## v0.3.4 – Hover to activate is the WoWBoxer way to switch (2026-10-29)
- **Hover to activate is the WoWBoxer way to switch windows** (owner's decision). The old notices next to the switch
  (Setup › Your squad, Settings › Switching windows) are gone, and so is the advice about other ways to switch
  windows (Guide, What's new, README, known issues). In their place, the facts: hover to activate is a Windows setting; it
  sends nothing to the game; WoWBoxer never sends keys or clicks.
- Behaviour is unchanged: off by default, only changed on your click, your own Windows values kept and restored
  (Settings › Restore, on quit if chosen, always on uninstall).
- **Website links now open https://wowboxer.com/** (the site's new domain) instead of the Vercel address: the Guide,
  the first-run screen, About and the rules link next to the switch.
  The README links to the website, and the GitHub repos list it as their website.

## v0.3.3 – Fix: the app did not start (2026-10-28)
- **v0.3.2 closed right away on start.** The Settings screen used the tooltip box style that only the Setup screen
  defined, so the main window could not be built. The style now lives in the shared theme. Installed v0.3.2 cannot
  update itself (it never gets far enough to check), so install this version with WoWBoxer-Setup.exe.
- CI and the release now start the built app and fail if it does not open its main window (`tools/smoke-start.ps1`),
  so a start-up crash like this cannot be released again.

## v0.3.2 – Start/Stop and hover to activate (2026-10-28)
Released at the owner's request before the live test on real WoW windows (needs the PC idle). Hover to activate
is off by default; its Windows values are unit-tested only so far.
- **Start / Stop placing windows.** The app opens **stopped** and leaves every window alone until you press **Start
  placing windows** (the main button while stopped). While started, a **■ Stop** button sits next to it; the tray menu
  has the same Start/Stop. Found by the owner: opening the app during a Retail session moved the Retail windows into
  the layout. Desktop layout shortcuts (`--start`) and `--resume` start at once; Settings › Windows › "Start placing
  windows when the app opens" (off by default) brings back the old behaviour. Opening clients from the app also starts.
- **Hover to activate, built in:** a switch for Windows' own "Activate a window by hovering over it with the mouse"
  (Ease of Access) in Your squad on the Setup tab, in Settings › Switching windows, in the tray menu and in the
  Guide's "Switch between windows" chapter (it replaces the button that opened the Windows setting). With it: a
  **Delay** slider (0–500 ms, 30 ms marked as recommended, written when you let go) and **Bring window to front when
  activated** (off keeps floating overlays visible; best with "Always on top"). Per user, no admin
  (`SystemParametersInfo` with `SPIF_UPDATEINIFILE | SPIF_SENDCHANGE`, so it is saved and applies at once). Changes
  made outside the app show up within a second. Off by default; the app never changes it on its own.
- **Your own values are kept:** the first change saves your Windows values (on/off, delay, bring to front).
  Settings › "Restore my original Windows settings" puts them back; "Restore them when WoWBoxer quits" (off by
  default) does it on quit; uninstalling always does it (Velopack uninstall hook).
- Notice next to the switch (WoW tooltip style) explaining that hover to activate is a Windows feature, not part of
  WoW, with links to the Guide chapter and the website's rules page. (Replaced in v0.3.4 by a short factual line.)
- Website links point to the live site (`wowboxer-site.vercel.app`) instead of a placeholder.
- New app-wide slider style (gold track, marked values).

## v0.3.1 – update test (2026-10-28)
A small release to check that installed copies of v0.3.0 update themselves.
- Docs: the release file list in `docs/releasing.md` matches what a release really contains.

## v0.3.0 – first public release (2026-10-28)
The first public release. Same app as v0.2.4 (plug and play), now installable from GitHub Releases with auto-update.
- **Install:** `WoWBoxer-Setup.exe` (stable link: `/releases/latest/download/WoWBoxer-Setup.exe`). Installs per user
  without admin rights and fetches the .NET 10 Desktop Runtime from Microsoft if it is missing. Also
  `WoWBoxer-Portable.zip` and `SHA256SUMS.txt`.
- **Updates:** installed copies update themselves from GitHub Releases (applied when you quit). A beta channel for
  prereleases exists; stable installs never see betas.
- **Open source:** README, CONTRIBUTING, SECURITY, CODE_OF_CONDUCT, issue/PR templates, updated privacy notes,
  code signing policy (SignPath Foundation application prepared; this release is unsigned).
- **Release pipeline:** notes from this file, stable file names, checksums, draft-then-publish, website notification.
- Highlights since the first builds (details below): layouts for 1–8 clients on one or more monitors, a to-scale
  monitor map, automatic placement of every new WoW window, Auto-fit action bar for Classic Era, always-on-top per
  window, layout sharing (`WBX1:` codes), tray, desktop shortcuts, Diagnose, and the `wbx` command line.

## Earlier builds (private)

### v0.2.4 – plug and play (2026-10-27)
Owner: "it works well, but too much is going on". Before/after: `docs/screenshots/setup-before-v0.2.4.png`,
`setup-after-v0.2.4.png` (+ `-details`, `settings-after-v0.2.4.png`).
- **Always watching:** the app always waits for WoW windows and puts each new one in the next free slot (placed again
  for 30 s while WoW loads); a closed window frees its slot, the others keep theirs; a window that already sits in a
  slot keeps it. The "Move WoW windows live" switch, "Apply to open windows", "Start squad", "Stop watching" and the
  start checklist are gone. **Pause watching** lives in the tray menu (and `--pause` / `--resume`, also sent to a running
  copy); while paused nothing is moved or kept on top.
- **Status instead of steps:** each slot on the map has a ring round its number (pulsing = Awaiting…, green =
  Connected, amber = Placing… / Moved) and a label; each squad row has the same chip. Title bar: "Awaiting clients ·
  1 of 3 connected" → "All 3 connected" (dot: pulsing gold / green / amber / grey when paused).
- **One primary button:** "OPEN N WOW CLIENTS" (login screens for the empty slots only, from the open clients' install,
  else the last used one) → "AWAITING CLIENTS 1/3" → "RE-ARRANGE" (snap everything back, also F5). "Open Battle.net
  instead" link next to it. Undo/Reset are icon buttons; "Saved automatically as …" stays.
- **No game selector:** every WoW install is treated the same (Classic Era, Forever, Retail, PTR …), found by its install
  folder. With windows of several installs open the squad follows the install with the most windows (tie: it stays
  with the one it follows; at the start the one opened first); the others are left alone with a notice "1 Forever
  window ignored · Include". Layouts no longer belong to a game. UI Scale, Auto-fit and account hints follow the
  squad's install.
- **Less on screen:** "Full action bar" switch gone (Auto-fit action bar does it, on by default); the map shows the
  monitors in use; Window rules, Action bar (UI Scale) and Tools (Identify all, Close clients I started, title bars
  back, Diagnose) moved to Settings; Saved layout is a compact dropdown with Save as… and ⋯ (Rename, Delete, share,
  import, capture); the help line is a "?" tooltip; the activity log opens from the status bar.
- **Squad rows:** one line per window – drag handle, number in the class colour, name (optional), pin, status chip,
  ▾. The ▾ details hold class, WoW account (+ last-played hint), Always on top, Identify, X/Y/W/H, Keep size and the
  action-bar line.
- **1 client = normal play:** the client numbers now go 1–8. Picking 1 makes one window fill the main monitor (no multiboxing) without closing the app; other open clients are left where they are. Back to 3 (or Undo) and the squad returns.
- Typing a name in a squad row no longer shows the faded placeholder ("Main", "Follower 1") under the text until it is saved.
- Changing a name, class or "on top" no longer re-arranges every window (only a change of the windows' places does).
- Fixes found while testing: an open row closed by itself after a moment (a focus style trigger undid the selection –
  now a focus handler keeps it); a window closed while being placed was reported as "WoW runs as administrator";
  extra windows were named after the squad's game.
- New tools: `tools/plug-and-play-check.ps1` (19 checks with fake WoW windows on monitor 2, `tools/fakewow/FakeWow.cs`);
  `ui-sweep.ps1` now needs the app started with `--pause`.

### v0.2.3 – owner's test of v0.2.2 fixed (2026-10-27)
- **One main screen:** Squad is merged into Setup – clients, layout, saved layout and window rules on the left, the map
  in the middle, "Your squad" on the right (rows per window: number, name, class, account, status, pin, Identify, drag
  ⋮⋮ to reorder). Selecting a row selects the window on the map and opens its details inline (X/Y/W/H, Always on top,
  Keep size, action bar). Start with Battle.net / Login screens, Apply and Start squad in the footer; tools, start
  checklist and activity at the bottom of the squad panel. Tabs: Setup · Guide · Settings · About.
- **Auto-fit action bar** (default on, Settings and the action-bar box): whenever no client of the install runs – app
  start, before Start squad, when the last client closes, or after a layout change – the UI Scale the layout needs is
  written (backup kept), with a notice on the map and a line in the activity log. "Fix action bar" stays as the
  manual fallback; the UI explains why it only works while the clients are closed. Confirmed in game: UI Scale 0.93
  shows the whole bar in the owner's 830×664 followers. Classic Era only for now (Forever's UI is not verified;
  the button works there).
- **Always on top, reliable:** applies instantly with live on or off; the open-window list now refreshes every 2 s
  app-wide (it only did on the Squad tab); Start squad's slot mapping drives the rows; a passive guard (WinEvent hooks:
  foreground, location, reorder – listening only) re-asserts on-top when anything changes it. A pin on the map and on
  each row shows the real state (red = being put right).
- Fixes found while testing: dragging a squad row did nothing in the new list (the list took the mouse); Undo after a
  row drag restored names but not which window/account was in which row; the guard logged our own changes as
  "set by something else"; "Unknown class" label shortened to "Unknown".
- `tools/topmost-check.ps1`: toggles with live off + 24 disturbance rounds (another program clears/sets on-top, window
  moved, foreground switched between our own windows).

### v0.2.2 – owner's test of v0.2.1 fixed (2026-10-27)
- **Always on top works both ways:** applied on every placement – also when the window is already in place (the main
  window never became topmost) – and cleared with HWND_NOTOPMOST when switched off (followers stayed on top). Also at
  app start and on every edit with live on. Checked on the real windows with `tools/topmost-check.ps1`.
- **Only the selected game is arranged:** each window's game comes from its install folder (`_classic_era_`,
  `_forever_` …; exe names are shared between games). Layouts remember their game (older files = Classic Era), each
  game remembers its last layout, and the WoW client/account hints follow the game. `wbx --game classic|forever`.
- **Forever client recorded:** `_forever_\Wow.exe`, class `waApplication Window`, starts in Windowed (Fullscreen)
  (`docs/wow-display-findings.md`).
- **Action bar, really solvable:** UI Scale is stored in the shared Config.wtf (verified on our own Forever client).
  "Fix action bar" writes the one UI Scale the squad needs (owner: 0.93) – only while all clients of that install are
  closed, with a backup – or shows the exact in-game steps. "UI Scale off" undoes it; "Shorten window instead" keeps
  the old 4:3 route. The action-bar mark is now measured on the open window (solid dot) instead of guessed (ring);
  "buttons clipped" starts below 1.26 (owner's screenshot; was 1.2). `wbx info`/`wbx snap` print the same verdict.
- **Visible version:** title bar and About show the version (was stuck at 0.1.0), "What's new" once after an update.
- Inspector: a window picker next to the header (keyboard and UI Automation friendly).

### v0.2.1 – "make it work" (unattended bug-hunt run)
- **Classes never guessed:** slots show "Unknown class" (neutral colour) until set. Name, class and WoW account are set
  per row on the Squad tab; the account list and a "last played here" hint (with Use) come read-only from the WTF
  folders. Plan for automatic classes via the WoWBoxer addon: `docs/classes-and-accounts.md`.
- **Drag and drop that stays in sync:** drag a Squad row by ⋮⋮ to move a character (name, class, account and its
  window) to another slot; drop a window onto another on the canvas to swap places. Rows, canvas and – with live on –
  the real windows always follow; Undo works for both.
- **Launch:** Start squad can open N WoW login screens (only the missing ones) instead of Battle.net; "Close clients I
  started" closes only those. Research in `docs/launch-research.md` (Battle.net auto-login is never used: it could
  disconnect a running client).
- **Action bar:** "Full action bar" layout switch, per-window "Fit action bar", in-game UI-scale hint (marked untested).
  UI-scale storage checked read-only (`docs/wow-display-findings.md`).
- **Fixes:** resize nudge left a window 2 px small (now off by default, re-places after); open windows already in a slot
  are matched to it ("Not in place" status); Start squad keeps the rows' order; second start with `--start NAME`
  reaches the running app; drag onto a text box did nothing; unnamed rows did not move real windows.
- **Testing:** `docs/test-plan.md` (full matrix with results), `tools/ui-sweep.ps1` (64 UI Automation checks, all
  passing), `tools/guarded-drag.ps1`; `docs/known-issues.md`, `docs/backlog.md`. 800 unit tests.

### v0.2 – "feels like a game client"
- **New look** after the website and the app mockup v0.2: custom "War Table" theme (navy panels with gold corner
  brackets, Cinzel headings, red/gold "Enter World" buttons, WoW-tooltip boxes, gold switches), custom title bar with
  the shield crest, tabs **Setup · Squad · Guide · Settings · About**, live status in the title bar, page transitions,
  glide animation when windows change place, new shield icon, installer splash and welcome screen.
- **Setup:** I. how many clients (2–8), II. layout cards with live previews of your monitors (Main + side, Overlays,
  Grid, 2 monitors, Free for all – one click applies), III. the canvas: the taskbar is drawn and labelled (the
  "unused strip" was the taskbar), "Cover the taskbar area" with an auto-hide check, only the monitors in use (or all),
  gold number medallions with an action-bar verdict per window, live move of open WoW windows, sticky footer
  (Undo · Reset to preset · saved automatically · Apply to open windows · Start squad), class colour per window.
- **Squad:** one row per character and its window (status Waiting → Placed, Identify, ▲▼ order), a live
  "Start your squad" checklist (Battle.net running, Play with account 1 … N), layout preview, activity log.
- **Guide:** quest-log chapters on a parchment page (prepare WoW, layouts, start, switching windows, troubleshooting,
  what it never does), a helper that opens the Windows hover setting, and a link to the website guide.
- **Exact sizes:** with title bars on, the aspect rule and the presets use the *game area* (window minus the 32 px
  caption/border, scaled with DPI), so "4:3" really gives the game a 4:3 picture.
- Core: Free-for-all preset, optional `class` per slot, `preset` per layout (for Reset); 797 tests.
- Fixes: opening the app never moves windows; the window being edited is drawn above its neighbours.
- Tested on the owner's PC with screenshots, UI Automation and a guarded real mouse drag on the app's own window.

### App (M2–M5)
- **WPF app** with the Windows 11 Fluent dark theme (Mica): monitors drawn to scale, colour-coded slots with size
  and aspect (green = 4:3+, full Classic action bar).
- **Editor:** drag to move, handles to resize, snapping to monitors and other slots (Alt = free), arrow-key nudge,
  Ctrl+arrows resize, Tab selection, numeric X/Y/W/H, always-on-top and keep-size per slot, undo (Ctrl+Z).
- **Layouts:** auto-saved in `%APPDATA%\WoWBoxer\Layouts\profiles`; new from preset, duplicate, rename, delete;
  `WBX1:` codes and `.json` files; capture the current windows.
- **Squad:** Start squad (Battle.net + watcher), Arrange now, reorderable window list, Identify (click-through
  numbers on each WoW window, never activated), give title bars back, Diagnose report, logs.
- **Tray icon**, single instance, `--tray` / `--start NAME`, desktop shortcut per layout, first-run screen.
- **Installer and auto-update** (Velopack, GitHub Releases): `release.yml` builds a 10 MB setup that installs the
  .NET 10 Desktop Runtime when missing. Unsigned until SignPath approves; see `docs/code-signing-policy.md`.
- `docs/privacy.md`: no telemetry; the update check is the only network call.
- Fix: the app's own process (`WoWBoxer.Layouts.exe` starts with "wow") was detected as a WoW client.
  Detection rules moved to Core with tests.
- Shared engine: `SquadPlan`, `Arranger`, `SquadWatcher`, `Diagnostics` in Win32, used by the CLI and the app.

### M1 follow-up
- `wbx snap` (PrintWindow pictures of each client, read-only) and Config.wtf display cvars in diagnose.
- Findings in `docs/wow-display-findings.md`: Classic's action bar is complete only at 4:3 or wider; 1.21 shows no
  black bars (the 5:4 rule is a soft guideline); Config.wtf is shared by all clients.

### M0–M1
- Repo created (private, MIT). Added CLAUDE.md, plan, research and the PowerShell prototype as reference.
- M0: solution skeleton (`WoWBoxer.Layouts.slnx`) with Core, Win32, Cli (`wbx`), App (WPF stub) and Core.Tests (xUnit);
  shared `Directory.Build.props` (nullable, warnings as errors), `global.json` (.NET 10 SDK),
  Per-Monitor-V2 / asInvoker manifests, GitHub Actions build + test on `windows-latest`.
- M1 Core: `wowboxer-layout/1` profile model + JSON, `WBX1:` share codes, validation; layout engine
  (% of work area → pixels, edge rounding, 5:4 shrink-anchor fit, per-slot fit override); presets
  `side`, `overlay`, `grid`, `dual` for 2–8 clients. `side` with 3 clients reproduces the launcher exactly on the
  reference setup (1690×1392 + 2× 870×696). 592 xUnit cases (presets × N × 1080p/1440p/21:9/4K/dual/mixed DPI).
- M1 Win32: port of the launcher's `FmWin` with `LibraryImport` (instead of CsWin32): game windows by class,
  `Wow*.exe` name and `\World of Warcraft\` path; monitors with work area and DPI; borderless; async no-activate
  placement; topmost for overlay slots; resize nudge; elevation check; oldest-first via `GetProcessTimes`.
- M1 CLI: `wbx start | arrange | diagnose | info | layout`. Start = 30 s re-apply per new window, one nudge,
  closed windows free their slot. Admin mismatch (UIPI) is explained, never auto-elevated (unlike the launcher).
  Logs and diagnose reports in `%LOCALAPPDATA%\WoWBoxer\Layouts\logs`, user profile path redacted.
- Field test (3 Classic Era clients, 2560×1392 work area): `wbx diagnose` and `arrange` find and place all
  windows exactly. Removing title bars makes WoW draw action bars/minimap at the wrong size; the 2 px resize
  nudge does not help. **Title bars are now kept by default**; `--borderless` opts in.
- Framed windows are placed by their visible edges (DWM extended frame bounds), so no gaps between them.
- New: `wbx capture --save FILE.json` saves the current arrangement (e.g. made with Windows Snap) as a layout;
  `wbx restore` gives windows their title bars back; `wbx info` shows the size the game renders at.
- Not ported: the launcher's `Shortcut` mode (the app's installer will make shortcuts in M5).
