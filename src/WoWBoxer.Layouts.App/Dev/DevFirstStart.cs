using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WoWBoxer.Layouts.App.ViewModels;

namespace WoWBoxer.Layouts.App.Dev;

/// <summary>
/// The Dev section in Settings and the restart behind <see cref="DevReset"/>. The file is reset by the NEW process, before
/// it reads the settings and after the old one has ended, so nothing the old one still saves can undo it.
/// </summary>
internal static class DevFirstStart
{
    private const string AfterExitSwitch = "--after-exit";

    private const string Question =
        "WoWBoxer Dev closes and opens again like a new install.\n\n" +
        "Reset:\n" +
        "•  the welcome screen and the version What's new has shown\n" +
        "•  the Ko-fi card: number of starts, \"a squad has started\", \"I've already supported WoWBoxer\"\n" +
        "•  closed notes, and the tab it opens on\n\n" +
        "Kept:\n" +
        "•  saved layouts and drafts\n" +
        "•  squad rows (accounts, who sits where)\n" +
        "•  hotkeys, WoW and Battle.net paths, and every other setting\n\n" +
        "As in a new install, the Ko-fi card shows once a squad has come up complete. The normal WoWBoxer is not touched.";

    /// <summary>The panel at the end of Settings.</summary>
    public static FrameworkElement Section(FrameworkElement view)
    {
        var button = new Button { Content = "Reset to first start (Dev only)", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        AutomationProperties.SetAutomationId(button, "DevResetFirstStart");
        button.Click += (_, _) =>
        {
            if (Window.GetWindow(view) is not { } owner || view.DataContext is not MainViewModel vm) return;
            if (!PromptWindow.Confirm(owner, "Reset to first start?", Question, "Reset and restart", "Cancel")) return;
            if (Demo.On) vm.Status.Report(Win32.StatusLevel.Info, "Demo mode: nothing was reset.");
            else Restart(vm);
        };
        var panel = new ContentControl
        {
            Style = (Style)view.FindResource("OrnatePanel"),
            Padding = new Thickness(24, 20, 24, 20),
            Margin = new Thickness(0, 16, 0, 0),
            Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "WoWBoxer Dev", Style = (Style)view.FindResource("H2") },
                    button,
                    new TextBlock
                    {
                        Style = (Style)view.FindResource("Explain"),
                        Text = "For testing what a new user sees: the welcome screen, first-time notes and the Ko-fi card start over. Layouts, drafts, squad rows, hotkeys and WoW paths are kept. It asks first, then restarts. The same from a script: " + DevReset.Switch + ".",
                    },
                },
            },
        };
        AutomationProperties.SetAutomationId(panel, "DevPanel");
        return panel;
    }

    /// <summary>Opens a new WoWBoxer Dev that waits for this one to end, resets and starts; then quits this one.</summary>
    public static void Restart(MainViewModel vm)
    {
        if (Updater.RestartingForUpdate || Environment.ProcessPath is not { } exe) return;
        try
        {
            using var next = Process.Start(new ProcessStartInfo(exe, [DevReset.Switch, AfterExitSwitch, Environment.ProcessId.ToString()]) { UseShellExecute = false });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            vm.Status.Report(Win32.StatusLevel.Warn, $"Could not restart WoWBoxer Dev, so nothing was reset: {e.Message}");
            return;
        }
        Updater.MarkRestarting();   // a restart, not a quit: hover to activate stays as it is
        Application.Current.Shutdown();
    }

    /// <summary>First thing at start: after <see cref="Restart"/>, wait for the old process. Returns the arguments without that switch.</summary>
    public static string[] WaitForOld(string[] args)
    {
        var i = Array.IndexOf(args, AfterExitSwitch);
        if (i < 0) return args;
        if (i + 1 < args.Length && int.TryParse(args[i + 1], out var pid))
        {
            try
            {
                using var old = Process.GetProcessById(pid);
                old.WaitForExit(20000);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // it has already ended
            }
        }
        return [.. args[..i], .. args.Skip(i + 2)];
    }

    /// <summary>The only running copy, before the settings are read: reset if asked to. Returns the arguments without the switch.</summary>
    public static string[] ResetIfWanted(string[] args)
    {
        if (!DevReset.Wanted(args)) return args;
        if (!DevReset.Apply(Path.Combine(AppSettings.Folder, "settings.json")))
            MessageBox.Show("The settings file could not be read or written, so nothing was reset.", AppFlavor.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
        return DevReset.Without(args);
    }
}
