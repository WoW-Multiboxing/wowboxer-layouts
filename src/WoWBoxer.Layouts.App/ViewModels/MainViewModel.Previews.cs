using System.Collections.ObjectModel;
using WoWBoxer.Layouts.App.Infrastructure;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App.ViewModels;

/// <summary>
/// Live previews (QoL round item 7, Settings › Experimental, off by default): DWM thumbnails of the chosen clients in a
/// small always-on-top WoWBoxer window (<see cref="PreviewWindow"/>). View only – no activation, no focus, no input.
/// </summary>
public sealed partial class MainViewModel
{
    public const string LivePreviewsFeature = "live-previews";

    private PreviewWindow? _previews;

    public bool LivePreviewsOn => ExperimentalFeatures.IsOn(_settings.Experimental, LivePreviewsFeature);

    /// <summary>Which clients to show (Settings › Experimental): one switch per client number; none ticked = every follower.</summary>
    public ObservableCollection<PreviewChoice> PreviewChoices { get; } = [];

    private void RefreshPreviewChoices()
    {
        var count = Current?.Slots.Count ?? 0;
        if (PreviewChoices.Count == count) return;
        PreviewChoices.Clear();
        for (var n = 1; n <= count; n++)
        {
            var number = n;
            PreviewChoices.Add(new PreviewChoice(number, _settings.PreviewClients.Contains(number), on =>
            {
                _settings.PreviewClients.Remove(number);
                if (on) _settings.PreviewClients.Add(number);
                _settings.Save();
                UpdatePreviews();
            }));
        }
    }

    /// <summary>Called every tick and when the switch changes: opens, updates or closes the previews window.</summary>
    private void UpdatePreviews()
    {
        if (Demo.Rendering) return;
        RefreshPreviewChoices();
        if (!LivePreviewsOn || Current is null)
        {
            ClosePreviews();
            return;
        }
        var open = Windows.Where(w => w.Slot >= 1).ToDictionary(w => w.Slot, w => w.Window.Handle);
        // "every follower" = all but the clients in a main slot now (a swap may have put another one there)
        var mains = WindowSwap.MainClients(Current, _swapPos).Select(c => c + 1).ToList();
        if (mains.Count == 0) mains = Current.Slots.Select((s, i) => (s, i)).Where(x => x.s.Role == SlotRole.Main).Select(x => x.i + 1).ToList();
        var clients = PreviewLayout.Clients(_settings.PreviewClients, open.Keys, mains)
            .Select(n =>
            {
                var row = n - 1 < Party.Count ? Party[n - 1] : null;
                var name = row?.EffectiveName is { Length: > 0 } effective ? effective : row?.Title ?? $"Window {n}";
                var label = $"{n}  {name}";
                return (open[n], new PreviewTile(n, label, row?.EffectiveClass?.Id, 0, 0));
            }).ToList();
        if (clients.Count == 0)
        {
            ClosePreviews();
            return;
        }
        if (_previews is null)
        {
            _previews = new PreviewWindow(_settings.PreviewLeft, _settings.PreviewTop, (left, top) =>
            {
                _settings.PreviewLeft = left;
                _settings.PreviewTop = top;
                _settings.Save();
            });
            _previews.Show();
        }
        _previews.Update(clients);
    }

    private void ClosePreviews()
    {
        _previews?.Close();
        _previews = null;
    }

    /// <summary>The app quits: the previews window goes with it.</summary>
    public void ClosePreviewsOnExit() => ClosePreviews();
}

/// <summary>One client number's switch for the live previews.</summary>
public sealed class PreviewChoice(int number, bool on, Action<bool> changed) : ObservableObject
{
    private bool _on = on;
    public int Number { get; } = number;
    public string Label => $"Window {Number}";

    public bool IsOn
    {
        get => _on;
        set
        {
            if (Set(ref _on, value)) changed(value);
        }
    }
}
