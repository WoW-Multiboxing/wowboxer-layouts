namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>A common problem and what to do about it (Help tab).</summary>
public sealed record HelpTopic(string Problem, string Fix);

/// <summary>The Help tab's "Common problems": the things players actually run into, each with the fix.</summary>
public static class HelpTopics
{
    public static IReadOnlyList<HelpTopic> All { get; } =
    [
        new("Nothing happens when a WoW window opens",
            "The app is stopped (the title bar says so). Press Start placing windows, bottom right on Setup. Settings can start it whenever the app opens."),
        new("The windows do not move at all",
            "Battle.net or WoW runs as administrator, and Windows lets no normal program move it. Close them, start Battle.net normally (not \"Run as administrator\") and try again. The Activity log says \"access denied\" when this is the cause."),
        new("A window jumps back after I move it",
            "While started, the app keeps every window in its slot. Move it on the map in Setup instead, or press Stop to place windows by hand."),
        new("The ends of the action bar are cut off",
            "The game picture is too narrow for the action bars you have on (Classic Era's main bar needs 4:3; on Forever bars 2 and 3 sit side by side and need more). Auto-fit action bar (on by default) sets a smaller UI Scale the next time all clients are closed. Or Settings › Fix action bar now, or ▾ › Shorten this window instead in Your squad."),
        new("The map says \"Needs the AddOn\", but I have the WoWBoxer AddOn",
            "The label says what is missing. \"Update the AddOn\": it needs 1.3.0 or newer. \"AddOn: fit is off\": in game turn on Setup › Fit action bars in the WoWBoxer AddOn. \"Other bar add-on\": Bartender4, Dominos or another one owns your bars, so make them smaller there. \"AddOn: not seen\": pick that window's WoW account in Your squad (▾) and log in there once. Then /reload or log out – WoW writes the AddOn's file only then, and WoWBoxer reads it from there."),
        new("My UI add-on looks broken after a swap in combat",
            "A swap only changes the windows' size, place and \"on top\" – no UI Scale, no game setting. A UI add-on that arranges itself by window size (reported with Ellesmere UI) then wants to move its bars and frames, and WoW does not let add-ons do that in combat, so it stays wrong until combat ends. Swap out of combat if a UI add-on lays itself out by window size. WoWBoxer can't wait for the end of combat by itself: it never reads the game."),
        new("I maximised a small window to see it full screen",
            "That is fine: WoWBoxer leaves a window you maximised alone. Restore it (the same title bar button, or a double-click on the title bar) and it goes back to its slot, on top again if the slot is. Re-arrange, or a swap that moves that window, restores it too."),
        new("WoWBoxer does not open",
            "It is probably running already, hidden in the tray (the icons by the clock; ^ shows the hidden ones): minimising WoWBoxer puts it there. Starting it again brings that window up. If it was started as administrator, quit it from its tray icon and start it normally. If it really cannot start, it says why and writes the details to %LOCALAPPDATA%\\WoWBoxer\\Layouts\\logs\\app.log."),
        new("Forever (or another client) maximises itself again",
            "It is in \"Windowed (Fullscreen)\". In game: Esc › Options › Graphics › Display Mode › Windowed, once. Then it can be placed."),
        new("The wrong character is in a window",
            "The first client you start gets window 1 (the main), the next window 2 … – start your main first. Each new login screen shows its number and the account you picked for it (▾ in Your squad). Already wrong? Drag the rows in Your squad by ⋮⋮ – the real windows follow, and WoWBoxer remembers it while the clients run. Identify (Your squad, Ctrl+I) shows which window is which."),
        new("A window on top is full size and covers everything",
            "The game put the window back to its own size. WoWBoxer never keeps a window on top while it is much larger than its slot – it puts it behind the main window – and stops resizing after a few tries. Tray › Release on top takes every window off \"on top\" at once; Re-arrange puts them back. If it keeps happening: in that client set Display Mode = Windowed."),
        new("A client will not move to the other monitor",
            "Type /console gxRestart in that client (it restarts the game's graphics), then press Re-arrange. A player with two monitors found that this lets the window move."),
        new("A layout hotkey does nothing",
            "Turn Layout hotkeys on in Settings › Advanced, and give that Layout slot a layout (a preset or a saved layout). Settings shows when another program, or another copy of WoWBoxer, has the combination – pick another one there. While WoWBoxer is stopped, the layout changes but the windows move only when you press Start."),
        new("Some WoW windows are ignored",
            "The squad follows the WoW install with the most open windows; another game's windows are left alone. \"Include\" in Your squad lets them join (until the app restarts)."),
        new("Windows activate while the mouse just passes over them",
            "Raise the hover delay (Your squad or Settings), or press Reset to default for 30 ms. Hover to activate is a Windows setting; turning it off stops it at once."),
        new("Hover to activate stops working while CurseForge is open",
            "A player reported this: hovering stopped switching windows while CurseForge was open, and worked again once CurseForge was closed. Close CurseForge fully (also its tray icon) while you play. WoWBoxer notes it in Activity when CurseForge is open and hover is on."),
        new("Hovering into a window takes up to a second",
            "Set the hover delay to 0 ms (Settings). WoWBoxer does nothing that Windows waits for when a window becomes active: it only re-reads each window's \"on top\" state, and only changes it when it differs from the layout. Players saw the same delay with other window tools (PowerToys), and it went away by itself after a while."),
        new("Shift, Ctrl or Alt does nothing after moving to another window",
            "Holding Shift/Ctrl/Alt while moving to another window: release and press it again there – the new window didn't see the key go down. That is how the game reads keys; WoWBoxer never sends keys."),
        new("The windows flip in front of each other without stopping",
            "Another program keeps changing a window's \"on top\" (PowerToys Always On Top, a pin or \"keep on top\" tool, or a second copy of WoWBoxer). WoWBoxer stops correcting that window and says so in Activity. Turn the other tool off for WoW, then press Re-arrange."),
        new("The layout is suddenly on one monitor",
            "A monitor of the layout is unplugged or off, so the app uses 1 monitor for now. Your saved layout is not changed: it comes back by itself when the monitor is on again."),
        new("Windows warns when installing (SmartScreen)",
            "The installer is not signed yet. Click More info › Run anyway, or check the file against SHA256SUMS.txt from the download page first."),
        new("Idle clients get disconnected after about 30 minutes",
            "The game does that to characters without input. WoWBoxer sends no input, ever – so it cannot keep them online."),
    ];
}
