using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WoWBoxer.Layouts.App.ViewModels;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// "--screenshots FOLDER --layout-check" (demo mode, nothing real on the PC is read or changed, the window stays
/// off-screen and never takes focus): turns layout hotkeys on, renders Settings › Advanced, then switches layouts through
/// the hotkey path and through the picker and writes <c>layout-check.json</c> – the same placement both ways, one
/// status line per switch, the newest of quick presses wins. Also the window rules note under the layout cards: shown for
/// tuned rules, its button (pressed in the real view) restores the defaults in one undo step (<c>setup-rules-*.png</c>).
/// And the note under the hover switch: its ✕, its "Do not show again" and the Settings switch (<c>setup-hover-note*.png</c>).
/// </summary>
internal static class LayoutHotkeyCheck
{
    public static async Task RunAsync(MainWindow main, string folder)
    {
        Directory.CreateDirectory(folder);
        var vm = main.ViewModel;
        main.WindowStyle = WindowStyle.None;
        main.ResizeMode = ResizeMode.NoResize;
        main.ShowActivated = false;
        main.ShowInTaskbar = false;
        main.WindowStartupLocation = WindowStartupLocation.Manual;
        main.Left = main.Top = -20000;
        main.Width = 1440;
        main.Height = 900;
        main.Show();

        var results = new List<object>();
        var ok = true;
        void Check(string name, bool pass, string detail)
        {
            ok &= pass;
            results.Add(new { name, pass, detail });
        }

        Sandbox.SetWindowCount(3);
        vm.ClientCount = 3;
        vm.SelectedLayout = vm.Layouts.First(c => c.Kind == PresetKind.Side);
        vm.Paused = false;
        await Settle();
        vm.LayoutHotkeysEnabled = true;
        vm.SwapHotkeysEnabled = true;

        // Settings › Advanced, rendered by itself at its full height
        vm.SelectedTab = AppTab.Settings;
        await Settle();
        if (Find(main, "AdvancedPanel") is { } panel) Save(Render(panel), Path.Combine(folder, "settings-advanced.png"));
        else Check("render", false, "AdvancedPanel not found");

        // 1) the hotkey path: Layout 2 (Overlays)
        var before = vm.Status.Lines.Count;
        vm.RunLayoutAction(LayoutActions.Slot(2), fromHotkey: true);
        await Landed(vm);
        var lines = vm.Status.Lines.Skip(before).Select(l => l.Message).ToList();
        var byHotkey = Rects(vm);
        var zHotkey = vm.Placed!.Slots.Select(s => s.Z.ToString()).ToList();
        Check("one line", lines.Count == 1 && lines[0] == "Layout: Overlays (Ctrl+Alt+Shift+F2)", string.Join(" | ", lines));
        Check("is Overlays", vm.Current?.Preset == PresetKind.Overlay, vm.CurrentLayoutText);

        // 2) the picker: back to Main + side, then the Overlays card
        vm.SelectedLayout = vm.Layouts.First(c => c.Kind == PresetKind.Side);
        await Landed(vm);
        vm.SelectedLayout = vm.Layouts.First(c => c.Kind == PresetKind.Overlay);
        await Landed(vm);
        var byPicker = Rects(vm);
        Check("same placement", byHotkey.SequenceEqual(byPicker), $"hotkey {string.Join(";", byHotkey)} / picker {string.Join(";", byPicker)}");
        Check("same on top", zHotkey.SequenceEqual(vm.Placed!.Slots.Select(s => s.Z.ToString())), string.Join(",", zHotkey));

        // 3) Next / Previous in slot order (1 Main + side, 2 Overlays, 3 Grid)
        vm.RunLayoutAction(LayoutActions.Next, fromHotkey: true);
        await Landed(vm);
        Check("next from 2 is 3", vm.Current?.Preset == PresetKind.Grid, vm.CurrentLayoutText);
        vm.RunLayoutAction(LayoutActions.Next, fromHotkey: true);
        await Landed(vm);
        Check("next wraps to 1", vm.Current?.Preset == PresetKind.Side, vm.CurrentLayoutText);
        vm.RunLayoutAction(LayoutActions.Previous, fromHotkey: true);
        await Landed(vm);
        Check("previous wraps to 3", vm.Current?.Preset == PresetKind.Grid, vm.CurrentLayoutText);

        // 4) quick presses during a switch: only the newest waits
        before = vm.Status.Lines.Count;
        vm.RunLayoutAction(LayoutActions.Slot(1), fromHotkey: true);
        vm.RunLayoutAction(LayoutActions.Slot(3), fromHotkey: true);
        vm.RunLayoutAction(LayoutActions.Slot(2), fromHotkey: true);
        await Landed(vm);
        await Landed(vm);
        lines = vm.Status.Lines.Skip(before).Select(l => l.Message).ToList();
        Check("newest wins", vm.Current?.Preset == PresetKind.Overlay && lines.Count == 2, string.Join(" | ", lines));

        // 5) swap starts fresh after a switch
        vm.RunSwapAction(SwapActions.Client(2));
        await Landed(vm);
        var swapped = vm.IsSwapped;
        vm.RunLayoutAction(LayoutActions.Slot(1), fromHotkey: true);
        await Landed(vm);
        Check("swap fresh", swapped && !vm.IsSwapped, $"swapped before: {swapped}, after: {vm.IsSwapped}");

        // 6) the window rules note under the layout cards, and its button
        vm.SelectedTab = AppTab.Setup;
        await Landed(vm);
        var standard = Rects(vm);
        bool NoteShown() => Find(main, "SetupRulesNote") is { IsVisible: true };
        Check("no rules note", !NoteShown() && vm.OptionsDifferText == "", vm.OptionsDifferText);
        SaveSetup("setup-rules-default.png");
        vm.SelectedAspect = vm.AspectChoices.First(a => a.Value == 1.25);
        await Landed(vm);
        Check("5:4 note", NoteShown() && vm.OptionsDifferText == "This layout uses 5:4 windows (standard is 4:3).", vm.OptionsDifferText);
        SaveSetup("setup-rules-one.png");
        vm.Borderless = true;
        vm.CoverTaskbar = true;
        vm.SelectedLayout = vm.Layouts.First(c => c.Kind == PresetKind.Grid);
        await Landed(vm);
        vm.SelectedLayout = vm.Layouts.First(c => c.Kind == PresetKind.Side);
        await Landed(vm);
        var tuned = vm.Current!;
        var tunedRects = Rects(vm);
        Check("card keeps rules", NoteShown() && tuned.Options is { MinAspect: 1.25, Borderless: true, UseTaskbarArea: true } && !tunedRects.SequenceEqual(standard), vm.OptionsDifferText);
        SaveSetup("setup-rules-three.png");
        vm.SelectedTab = AppTab.Settings;
        await Settle();
        if (Find(main, "RulesDiffer") is { IsVisible: true } settingsNote) Save(Render(settingsNote), Path.Combine(folder, "settings-rules.png"));
        else Check("settings note", false, "RulesDiffer not shown");
        vm.SelectedTab = AppTab.Setup;
        await Settle();
        if (Find(main, "SetupUseDefaultRules") is System.Windows.Controls.Button button)
            ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(button)).Invoke();
        await Landed(vm);
        Check("use defaults", !NoteShown() && vm.Current!.Options == LayoutOptions.Defaults && Rects(vm).SequenceEqual(standard), string.Join(";", Rects(vm)));
        vm.UndoCommand.Execute(null);
        await Landed(vm);
        Check("one undo step", NoteShown() && vm.Current!.Options == tuned.Options && vm.Current.Slots.SequenceEqual(tuned.Slots) && Rects(vm).SequenceEqual(tunedRects), vm.OptionsDifferText);

        // 7) "Hide the Windows taskbar": the preset is rebuilt for the full height on both monitors' areas and comes back
        vm.SelectedTab = AppTab.Setup;
        await Settle();
        vm.UseDefaultRulesCommand.Execute(null);
        await Landed(vm);
        var shown = Rects(vm);
        var hide = Find(main, "HideTaskbar") as System.Windows.Controls.CheckBox;
        void Toggle() => ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(hide!)).Toggle();
        Check("taskbar off first", hide is { IsChecked: false } && !Sandbox.TaskbarAutoHides, $"{hide?.IsChecked}");
        if (hide is not null)
        {
            Toggle();
            await Landed(vm);
            var full = Rects(vm);
            var bottom = vm.Windows.Max(w => WindowFinder.VisibleRectOf(w.Window.Handle).Bottom);
            Check("taskbar hidden", vm.TaskbarHide.Enabled && Sandbox.TaskbarAutoHides && vm.Monitors.All(m => m.WorkArea == m.Bounds), $"{vm.Monitors.Count} monitors");
            SaveSetup("setup-taskbar-on.png");
            Check("full height", bottom == vm.Monitors[0].Bounds.Bottom && !full.SequenceEqual(shown) && vm.Current?.Preset == PresetKind.Side, string.Join(";", full));
            Toggle();
            await Landed(vm);
            Check("taskbar back", !vm.TaskbarHide.Enabled && !Sandbox.TaskbarAutoHides && Rects(vm).SequenceEqual(shown), string.Join(";", Rects(vm)));
            vm.Paused = true;
            Toggle();
            await Landed(vm);
            Check("stopped: not moved", Sandbox.TaskbarAutoHides && Rects(vm).SequenceEqual(shown), string.Join(";", Rects(vm)));
            vm.Paused = false;
            await Landed(vm);
            await Settle();
            Check("started: full height", Rects(vm).SequenceEqual(full), string.Join(";", Rects(vm)));
            Sandbox.TaskbarAutoHides = false;   // the user shows it in Windows' settings
            await Settle();
            await Settle();
            await Landed(vm);
            Check("shown in Windows", !vm.TaskbarHide.Enabled && hide.IsChecked == false && Rects(vm).SequenceEqual(shown), $"switch {vm.TaskbarHide.Enabled}; {string.Join(";", Rects(vm))}");
            SaveSetup("setup-taskbar-off.png");
            vm.SelectedTab = AppTab.Settings;
            await Settle();
            if (Find(main, "WindowsPanel") is { } windows) Save(Render(windows), Path.Combine(folder, "settings-windows.png"));
            else Check("render", false, "WindowsPanel not found");
        }

        // 8) the note under the hover switch: ✕ until the next start, "Do not show again" for good, Settings brings it back
        vm.SelectedTab = AppTab.Setup;
        await Settle();
        FrameworkElement? HoverNote() => Find(main, "HoverNote") is { IsVisible: true } note ? note : null;
        // what the next start would show: the saved settings file (the demo's own), read into a new switch
        bool NextStart() => new HoverViewModel(AppSettings.Load(), vm.Status, () => { }, _ => { }).NoteVisible;
        Check("hover note", HoverNote() is not null && NextStart(), $"visible {vm.Hover.NoteVisible}");
        SaveSetup("setup-hover-note.png");
        if (Find(main, "CloseHoverNote") is System.Windows.Controls.Button close)
            ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(close)).Invoke();
        await Settle();
        Check("note closed", HoverNote() is null && vm.Hover.ShowNote && NextStart(), $"next start {NextStart()}");
        SaveSetup("setup-hover-note-closed.png");
        vm.SelectedTab = AppTab.Settings;
        await Settle();
        var showNote = Find(main, "ShowHoverNote") as System.Windows.Controls.CheckBox;
        void ToggleNote() => ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(showNote!)).Toggle();
        Check("note setting", showNote is { IsChecked: true }, $"{showNote?.IsChecked}");
        if (showNote is not null)
        {
            ToggleNote();
            ToggleNote();
            vm.SelectedTab = AppTab.Setup;
            await Settle();
            Check("closed note back", HoverNote() is not null, $"visible {vm.Hover.NoteVisible}");
            var link = HoverNote() is Border { Child: DockPanel box }
                ? box.Children.OfType<TextBlock>().SelectMany(t => t.Inlines).OfType<System.Windows.Documents.Hyperlink>()
                    .FirstOrDefault(h => System.Windows.Automation.AutomationProperties.GetAutomationId(h) == "HideHoverNote")
                : null;
            if (link is not null)
                ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.HyperlinkAutomationPeer(link)).Invoke();
            await Settle();
            Check("do not show again", link is not null && HoverNote() is null && !NextStart() && showNote.IsChecked == false, $"next start {NextStart()}");
            ToggleNote();
            await Settle();
            Check("shown again", HoverNote() is not null && NextStart(), $"next start {NextStart()}");
        }

        void SaveSetup(string file)
        {
            var root = (FrameworkElement)main.Content;
            main.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            Save(bitmap, Path.Combine(folder, file));
        }

        File.WriteAllText(Path.Combine(folder, "layout-check.json"),
            JsonSerializer.Serialize(new { ok, results }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    private static List<string> Rects(MainViewModel vm) =>
        vm.Windows.OrderBy(w => w.Slot).Select(w => $"{w.Slot}:{WindowFinder.VisibleRectOf(w.Window.Handle)}").ToList();

    /// <summary>Waits for the live arrange and the switch's landing (demo windows land at once).</summary>
    private static async Task Landed(MainViewModel vm)
    {
        await Task.Delay(1500);
        for (var i = 0; i < 40 && vm.Busy; i++) await Task.Delay(100);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static async Task Settle()
    {
        await Task.Delay(1600);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static FrameworkElement? Find(DependencyObject root, string automationId)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && System.Windows.Automation.AutomationProperties.GetAutomationId(fe) == automationId) return fe;
            if (Find(child, automationId) is { } found) return found;
        }
        return null;
    }

    private static RenderTargetBitmap Render(FrameworkElement element)
    {
        // laid out at its full height, not cut by the scroll viewer
        element.Measure(new Size(element.ActualWidth, double.PositiveInfinity));
        var size = new Size(element.ActualWidth, element.DesiredSize.Height);
        element.Arrange(new Rect(size));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0B, 0x0E, 0x14)), null, new Rect(size));
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(size));
        }
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
