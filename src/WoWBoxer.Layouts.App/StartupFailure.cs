using System.IO;
using System.Windows;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// WoWBoxer could not start (or stopped on an error nobody caught): the details go to the log file and the player gets a
/// plain message, instead of a window that never comes. Uses nothing but Windows' own message box – the app's styles may
/// be what failed.
/// </summary>
internal static class StartupFailure
{
    private static int _reported;

    /// <summary>The app was up: the error ended a running WoWBoxer, it did not keep it from starting.</summary>
    public static bool Started { get; set; }

    private static string What => Started ? "stopped because of an error" : "could not start";

    /// <summary>The log line(s) for an error, without the Windows user name.</summary>
    public static string LogText(Exception error, DateTime now)
    {
        var text = $"WoWBoxer {Version} {What}: {error}";
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (user.Length > 0) text = text.Replace(user, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return $"{now:yyyy-MM-dd HH:mm:ss} Error  {text}{Environment.NewLine}";
    }

    /// <summary>Writes the error to <paramref name="file"/>. Returns false when that is not possible either.</summary>
    public static bool Write(Exception error, string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.AppendAllText(file, LogText(error, DateTime.Now));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static string Message(Exception error, string? logFile) =>
        $"{AppFlavor.Name} {What}.\n\n{error.GetBaseException().Message}\n\n"
        + (logFile is null ? "" : $"The details are in the log file:\n{logFile}\n\n")
        + "Start it again. If that does not help, restart the PC, then install WoWBoxer again from wowboxer.com (your layouts are kept) "
        + "or ask in #help on the WoWBoxer Discord and add the log file.";

    /// <summary>Log and message, once per run.</summary>
    /// <param name="quiet">No message box (--screenshots, --layout-check: nobody is there to close it).</param>
    public static void Report(Exception error, bool quiet)
    {
        if (Interlocked.Exchange(ref _reported, 1) != 0) return;
        var file = ViewModels.StatusLog.LogFile;
        var written = Write(error, file);
        Console.Error.WriteLine(error);
        if (!quiet) MessageBox.Show(Message(error, written ? file : null), AppFlavor.Name, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private static string Version => typeof(StartupFailure).Assembly.GetName().Version?.ToString(3) ?? "";
}
