using Microsoft.Win32;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// The <c>wowboxer://</c> link type for layout links from the website (backlog 14), registered per user
/// (<c>HKCU\Software\Classes\wowboxer</c>; no administrator rights) by installed copies at start. A link starts WoWBoxer
/// – or hands the link to the running one – which opens its normal import dialog; nothing is applied by itself.
/// Removed on uninstall when it still points at this install.
/// </summary>
public static class LinkProtocol
{
    private const string Key = @"Software\Classes\" + DeepLink.Scheme;

    /// <summary>An installed copy (Velopack's launcher next to "current"); a build run from bin never registers.</summary>
    private static bool Installed => !string.Equals(ViewModels.MainViewModel.LauncherPath(), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    private static string Command => $"\"{ViewModels.MainViewModel.LauncherPath()}\" \"%1\"";

    /// <summary>Registers (or refreshes) the link type for this install. Errors are ignored – links are a convenience.</summary>
    public static void Register()
    {
        if (Demo.On || !Installed) return;
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(Key);
            using var command = Registry.CurrentUser.CreateSubKey(Key + @"\shell\open\command");
            if (command.GetValue(null) as string == Command) return;
            root.SetValue(null, "URL:WoWBoxer layout link");
            root.SetValue("URL Protocol", "");
            using (var icon = Registry.CurrentUser.CreateSubKey(Key + @"\DefaultIcon")) icon.SetValue(null, $"\"{ViewModels.MainViewModel.LauncherPath()}\",0");
            command.SetValue(null, Command);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
        }
    }

    /// <summary>Velopack's uninstall hook: the link type goes too, if it is this install's.</summary>
    public static void RemoveOnUninstall()
    {
        try
        {
            using var command = Registry.CurrentUser.OpenSubKey(Key + @"\shell\open\command");
            if (command?.GetValue(null) is string cmd && cmd.Contains(ViewModels.MainViewModel.LauncherPath(), StringComparison.OrdinalIgnoreCase))
            {
                command.Dispose();
                Registry.CurrentUser.DeleteSubKeyTree(Key, throwOnMissingSubKey: false);
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
        }
    }
}
