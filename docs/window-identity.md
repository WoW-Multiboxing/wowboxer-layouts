# Window identity: which character runs in which WoW window

Status: prototype on `feature/window-identity` (2026-12-22), used by the app for Your squad, window titles, previews and action bars. AddOn side:
`wowboxer-addon/docs/window-mark.md`. The two docs and both test suites hold the same format.

**Rule:** identity belongs to the client *process* (id + start time). It is never taken from a slot, a position, a window
number, the start order or a window title (WoWBoxer writes those itself). What is not certain stays unknown.

## Signals tried (live, three Forever clients, read-only)
| Signal | Result | Used |
|---|---|---|
| **Mark drawn by the AddOn**, read with `PrintWindow` | the only live and exact one; see below | **main evidence** |
| Command line | identical on all clients | no |
| Open files (Windows' Restart Manager) | no client keeps any file in `WTF\Account` open (1,363 files; control: all three hold `gx.log`) | no |
| Bytes written per process (`GetProcessIoCounters`) | a save writes many MB, an idle client 32 bytes in 20 s. Only at logout and `/reload`, and only if WoWBoxer was running. Seen on 5 of 5 real saves with 3 clients (13-25 MB from one client, under 1 kB from the others) | cross-check, fallback |
| `WowVoiceProxy` start time against the AddOn's `loggedInAt` | ambiguous when two characters log in together | no |
| Window title, start order, AddOn squad slot | ours, or simply not the window | never |
| Character name alone | the same name existed on two accounts of the test PC | never for the account |

## The mark
One row of 38 cells of 2×2 pixels at the top left of the game's picture: six cells to measure brightness, 31 data cells
(version, the account's random number, a hash of the character's name, class, level, squad slot, CRC-16), one end cell.
Bit layout in `window-mark.md`; code in `WindowMarkCode`.

- **Only the window's own picture** (`WindowCapture.CaptureOwn`, `PrintWindow` with `PW_RENDERFULLCONTENT`). Never a copy
  of the screen: over a covered window that shows the *other* window's mark. Checked on a live client with a white patch
  over its corner: the screen copy read 255, the window's own picture did not change (82.1 → 82.2).
- The levels are measured in the header, so brightness and gamma may differ. Every cell, the version and the checksum
  must fit, else there is no answer.
- Cost: 164×8 pixels, then once down the left edge when there is no mark. 20–70 ms per window, nearly all of it waiting
  for a frame, so call it off the UI thread every few seconds. 300 readings of clients without a mark: 0 false marks.

## From mark to account (`WindowIdentities.Resolve`)
1. The one account whose `WoWBoxer.lua` holds the mark's number (`bridge.window.id`).
2. First session, number not saved yet: the one account without a number where the AddOn saw this character with this
   class and whose folders have its full name; else the one account with a folder of that name.
3. Several left: the account this client was seen writing, if it is one of them. Else no account, but still the name,
   class, level and squad slot, which come from the mark itself.

One account in two windows is impossible, so then neither gets it. If the mark and the written files disagree, the mark
wins and `Conflict` is set.

## What happens when …
| Case | Result |
|---|---|
| Swap hotkey, drag-swap, Re-arrange, another layout, layout hotkey | nothing changes: same process |
| Title bars on/off | same process; the client area is read, so the mark is in the same place |
| Covered, in the background, other monitor | read as usual |
| Minimised | cannot be read: what is known stays |
| `/reload`, loading screen | remembered (`Live` false), then seen again |
| Log out to another character | remembered until the next login, then the new one; the account number is the same |
| Another account logs in, in the same or another window | the new mark counts; a window that only remembered that account lets go of it |
| Client crashes and restarts | new process: unknown until its first mark; the others keep theirs |
| WoWBoxer restarts | `window-identity.json` (process id, start time, mark) is read back; pruned to running processes |
| Squad order or level changes | the AddOn redraws at once, no `/reload` needed |
| Window resized | the AddOn redraws; a stretched picture is read at 2, 3 or 4 pixels per cell, else at the next look |
| Black bars (narrower than 5:4) | the left edge is searched from top to bottom |
| Copied WTF folders (same number twice) | told apart by character folders or written files, else no account |
| AddOn missing, or too old for the mark (no `window.id` in its file) | as before the marks: only the name, class and account set by hand; no name from its files on an open window, no "not matched" |
| Mark turned off after it was used | the user's own pick, else the written files, else "not matched" |
| Interface hidden (Alt-Z) | the mark stays (its frame has no parent) |

## Not checked yet (needs the AddOn in the real game)
- That the client draws the strip pixel for pixel, on Forever and Classic Era. `wbx identity --rounds 100` shows it.
- Colour-blind filters and unusual gamma. A filter that mixes the colours gives "no mark", not a wrong one.
- HDR, and another addon that draws over the very same corner at the same strata.

## Privacy
Nothing leaves the PC and nothing is sent to the game. The picture is a few rows of the window's corner (the left edge
when there is no mark), kept in memory only. The mark and `window-identity.json` hold numbers and hashes, no names. Hashes
are not secrets: somebody with a lossless screenshot and a guess at the name can check the guess. `wbx identity` shows
names on the console only; its log file has them masked.

## In the app
`MainViewModel.Addon.cs`: `WindowIdentityReader.Scan` every 5 s off the UI thread, `ClientWriteSampler` +
`ClientAccounts.WriterOf` into `NoteWrite` when an account's file changes, then `Resolve`. `SquadRows.For` decides what a
row shows: the window's mark, else the user's own account pick, else the client seen writing files, else "not matched". A
mark also beats the name and class saved in the layout (they belong to slot N, not to the window). The AddOn's squad slot is
never used to pick a row. Map labels, Identify, titles, streamer titles, previews and each slot's action bars take the same answer.
