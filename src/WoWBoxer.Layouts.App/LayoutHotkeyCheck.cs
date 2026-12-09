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
/// status line per switch, the newest of quick presses wins.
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
