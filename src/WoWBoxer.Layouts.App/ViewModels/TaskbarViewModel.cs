using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// "Hide the Windows taskbar while WoWBoxer runs" (Settings › Windows; off by default, owner 2026-12-22): Windows' own
/// auto-hide, so layouts get the full screen height. Changed only on the user's click (and again at the next start while
/// the switch is on); their own state is saved first and put back on Off, when the app quits and on uninstall.
/// </summary>
public sealed class TaskbarViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly StatusLog _status;
    private readonly Action _changed;
    private readonly TaskbarHiding _hiding;

    /// <param name="changed">Windows' work areas may be different now: re-read the monitors.</param>
    public TaskbarViewModel(AppSettings settings, StatusLog status, Action changed)
    {
        _settings = settings;
        _status = status;
        _changed = changed;
        _hiding = For(settings);
    }

    private static TaskbarHiding For(AppSettings settings) => new(new Taskbar(), () => settings.TaskbarOriginal, own =>
    {
        settings.TaskbarOriginal = own;
        settings.Save();
    });

    public bool Enabled
    {
        get => _settings.HideTaskbar;
        set
        {
            if (value == _settings.HideTaskbar) return;
            if (value)
            {
                if (!_hiding.Hide())
                {
                    _status.Warn("Windows did not accept hiding the taskbar, so nothing was changed.");
                    OnPropertyChanged();
                    return;
                }
                Save(true);
                _status.Ok("The Windows taskbar hides itself while WoWBoxer runs. Move the mouse to the screen edge or press the Windows key to see it.");
            }
            else
            {
                Save(false);
                if (_hiding.PutBack()) _status.Ok("Hide the Windows taskbar is off: your own taskbar setting is back.");
                else _status.Warn("Windows did not take your own taskbar setting back. WoWBoxer tries again when it quits and at its next start.");
            }
            _changed();
        }
    }

    private void Save(bool on)
    {
        _settings.HideTaskbar = on;
        _settings.Save();
        OnPropertyChanged(nameof(Enabled));
    }

    /// <summary>The app opened: hidden again while the switch is on; else puts back what an earlier run could not.</summary>
    public void OnAppStart()
    {
        if (_settings.HideTaskbar) _hiding.Hide();   // no taskbar yet (Windows is signing in): Refresh does it
        else if (_settings.TaskbarOriginal is not null) _hiding.PutBack();
        else return;
        _changed();
    }

    /// <summary>Once a second: follows Windows' own setting and an Explorer that restarted.</summary>
    public void Refresh()
    {
        if (!_settings.HideTaskbar || _hiding.Check() != TaskbarHiding.Seen.ShownByUser) return;
        Save(false);
        _status.Info("The taskbar was set to always show in Windows, so WoWBoxer's \"Hide the Windows taskbar\" is off now.");
        _changed();
    }

    /// <summary>The app quits: the user's own taskbar setting back. The switch stays on for the next start.</summary>
    public void OnAppExit() => _hiding.PutBack();

    /// <summary>Velopack's uninstall hook: the app goes away, so does its change to Windows.</summary>
    public static void RestoreOnUninstall() => For(AppSettings.Load()).PutBack();
}
