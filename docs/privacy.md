# Privacy

WoWBoxer (the app) collects **no telemetry**, shows no ads and has no accounts. Nothing about you, your PC or
your characters is sent anywhere.

## Network calls (three, all behind one switch)
**1. The update check.** An installed copy asks GitHub Releases (`github.com/WoW-Multiboxing/wowboxer-layouts`) whether a newer version
exists when the app starts, and downloads it if so. That is a normal web request to GitHub. GitHub sees your IP
address, as with any download ([GitHub's privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement)).
No identifier, setting or usage data is sent. Switch it off in **Settings → Updates and privacy**
(or `"checkForUpdates": false` in `settings.json`). A portable copy or one built from source never checks.

**2. The community links.** At most once a day the app reads `https://wowboxer.com/links.json` – a tiny file with
the Discord, YouTube, website and Ko-fi links (format `wowboxer-links/1`; the `kofi` key is new, and older app versions
simply ignore it), so they can change without a new version. It is a plain `GET` request with no
cookies, identifiers or data about you (the website sees your IP address, as with any page). The file is kept in
`%LOCALAPPDATA%\WoWBoxer\Layouts\links.json`; until it has been read, or when it cannot be, the links built into the
app are used. Only https links to discord.gg/discord.com, youtube.com, wowboxer.com and ko-fi.com are accepted from it. The same
switch (**Check for updates**) turns this off too.

**3. The supporter names.** If `links.json` names a supporters file (`kofiSupporters`, accepted only on wowboxer.com), the
app reads it at most once a day: `https://wowboxer.com/supporters.json`, the names of people who supported WoWBoxer on
Ko-fi in the last 14 days, as the website publishes them (no amounts). It is the same plain `GET` request: no cookies,
identifiers or data about you (the website sees your IP address, as with any page). The app shows the names in the thank-you
line at the bottom of the window and in About, and nothing that is not in the file. The file is kept in
`%LOCALAPPDATA%\WoWBoxer\Layouts\supporters.json`; a copy that could not be renewed for 14 days is not shown any more.
**Settings → Windows → Show supporter thank-you** hides the line. **Check for updates** off stops the request too, so with
it off the app uses no network at all.

Opening a link (the Discord, YouTube and website icons, or "Post in Discord") opens it in your browser – that is you
visiting the site, not the app sending anything.

**Ko-fi (Support WoWBoxer).** The red Support button in the title bar, the heart in the status bar, the About block and
the support card open Ko-fi only when you click them: either Ko-fi's own page in a WoWBoxer window (Microsoft Edge
WebView2) or, with "Continue in browser", `ko-fi.com` in your default browser. Ko-fi (and its card or PayPal checkout)
handles any payment; WoWBoxer never sees it, reads nothing from the page and sends nothing. Cookies from that window are
kept on your PC in WoWBoxer's own folder (`%LOCALAPPDATA%\WoWBoxer\Layouts\WebView2`). The Ko-fi link is
just a link: clicking it opens Ko-fi, and the app sends nothing. The card in Setup keeps a few plain numbers in your
local settings file – how often the app opened, whether a squad has come up complete once, and when you clicked
"I've already supported WoWBoxer" – only to decide when to show it. They never leave your PC.

The installer may also download the .NET 10 Desktop Runtime from Microsoft, once, if your PC does not have it.

## What stays on your PC
| What | Where |
|---|---|
| Layouts | `%APPDATA%\WoWBoxer\Layouts\profiles\*.json` |
| Settings: window titles, update check, Battle.net / WoW paths, the WoW account names you pick per slot (for the "last played" hint), your original hover-to-activate values and taskbar setting | `%APPDATA%\WoWBoxer\Layouts\settings.json` |
| Which running WoW client plays which character (process id, start time, numbers and hashes; the WoW account name when it was seen saving) | `%APPDATA%\WoWBoxer\Layouts\window-identity.json` |
| Logs, Diagnose reports and problem reports (`wowboxer-report-*.txt`) | `%LOCALAPPDATA%\WoWBoxer\Layouts\logs` |
| The community links and supporter names files and when they were last read | `%LOCALAPPDATA%\WoWBoxer\Layouts\links.json`, `supporters.json`, `links.checked`, `supporters.checked` |
| The app itself (installed copy) | `%LOCALAPPDATA%\WoWBoxer.Layouts` |

Logs and Diagnose reports replace your Windows user folder with `%USERPROFILE%`. Shared layouts (`WBX1:` codes and
layout files) contain only window positions, sizes, names you typed for the slots and class colours. They never
contain account names. Uninstalling removes the app. Delete the two `WoWBoxer` folders to remove your data too.

## What it reads and writes on your PC
- **Reads:** the list of running processes and windows (to find WoW and Battle.net), the monitor layout, and in your
  WoW folder: `WTF\Config.wtf` (display settings) and the folder names under `WTF\Account` (which accounts and
  characters have played on this PC). It never reads game memory.
- **Writes, only if you use it:** *Auto-fit action bar* sets `uiScale`/`useUiScale` in `Config.wtf` while all
  clients of that install are closed, and keeps a one-time backup `Config.wtf.wowboxer-backup`. Nothing else in the
  file changes.
- **Changes a Windows setting, only if you switch it on:** *Hover to activate windows* sets Windows' own "Activate a
  window by hovering over it with the mouse", its delay and "bring to front" for your Windows user (stored by Windows
  under `HKCU\Control Panel\Desktop`). Your values from before the first change are kept in `settings.json`
  (`hoverOriginal`) and put back by Settings › Restore, on quit if you choose, and when you uninstall.
  *Hide the Windows taskbar while WoWBoxer runs* sets Windows' own "Automatically hide the taskbar". Your own state is
  kept in `settings.json` (`taskbarOriginal`) meanwhile and put back when you turn it off, quit or uninstall.
- It never sends keystrokes or clicks to the game.

## Reporting a problem
**Report a problem** (the Help tab, the tray menu) builds a report on your PC:
app and Windows version, the layout, client count, monitors (resolution and scale), each slot's window status, the
action-bar / UI Scale state, the hover-to-activate and taskbar settings and the last 50 log lines. Your Windows user folder and user
name, your WoW account names and your character names are replaced with `%USERPROFILE%`, `<user>`, `<account>` and
`<character>`. You see the whole report and can change anything before it leaves the window.

**Post in Discord** then copies it to the clipboard (one Discord message: your "What happened?" text and the report as
a code block), saves a longer report – plus a read-only Diagnose that moves no window, and the last 300 log lines, also
redacted – as a `.txt` in the logs folder, and opens the invite to `#help` on the WoWBoxer Discord. You paste it
yourself; the app never posts anything, and has no webhook or bot token. The `.txt` is only shared if you drag it into
Discord yourself. Diagnose (Help tab) still writes its own report file; nothing is uploaded.
