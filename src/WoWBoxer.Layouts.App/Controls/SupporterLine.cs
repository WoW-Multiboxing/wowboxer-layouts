using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WoWBoxer.Layouts.Core;

namespace WoWBoxer.Layouts.App.Controls;

/// <summary>
/// The supporter names of the thank-you line: every name rolls by slowly, round and round, and stops while the mouse is over
/// the line. Without animations (Windows' "Animation effects" or the app's Animations setting off) one name at a time fades
/// in and out instead. Each name is a TextBlock of its own with plain text, so nothing in a name is ever read as markup and
/// a right-to-left name does not turn its neighbours around. Nothing moves while the window is minimised or in the tray.
/// </summary>
public sealed class SupporterLine : Canvas
{
    public static readonly DependencyProperty NamesProperty = DependencyProperty.Register(nameof(Names), typeof(IReadOnlyList<string>), typeof(SupporterLine),
        new PropertyMetadata(Array.Empty<string>(), (d, _) => ((SupporterLine)d).Rebuild()));
    public static readonly DependencyProperty AnimationsProperty = DependencyProperty.Register(nameof(Animations), typeof(bool), typeof(SupporterLine),
        new PropertyMetadata(true, (d, _) => ((SupporterLine)d).Rebuild()));
    public static readonly DependencyProperty ForegroundProperty = TextBlock.ForegroundProperty.AddOwner(typeof(SupporterLine));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(SupporterLine), new PropertyMetadata(Brushes.Goldenrod));

    private static readonly Duration FadeTime = new(TimeSpan.FromMilliseconds(500));

    private readonly TranslateTransform _offset = new();
    private readonly DispatcherTimer _next = new() { Interval = SupporterRoll.NameTime };
    private AnimationClock? _clock;
    private FrameworkElement? _names;
    private FrameworkElement? _copy;
    private double _round;
    private int _index;
    private Window? _window;

    public SupporterLine()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;   // the mouse is "over" the gaps too
        MouseEnter += (_, _) => Hold();
        MouseLeave += (_, _) => Hold();
        _next.Tick += (_, _) => NextName();
        SizeChanged += (_, _) => LayOut();
        IsVisibleChanged += (_, _) => Rebuild();
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += OnSystemChanged;
            _window = Window.GetWindow(this);
            if (_window is not null) _window.StateChanged += OnWindowState;
            Rebuild();
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= OnSystemChanged;
            if (_window is not null) _window.StateChanged -= OnWindowState;
            _window = null;
            Clear();
        };
    }

    public IReadOnlyList<string> Names { get => (IReadOnlyList<string>)GetValue(NamesProperty); set => SetValue(NamesProperty, value); }
    public bool Animations { get => (bool)GetValue(AnimationsProperty); set => SetValue(AnimationsProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    /// <summary>The cups and dots.</summary>
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    private void OnSystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) Dispatcher.BeginInvoke(Rebuild);
    }

    private void OnWindowState(object? sender, EventArgs e) => Hold();

    private void Clear()
    {
        _next.Stop();
        _offset.ApplyAnimationClock(TranslateTransform.XProperty, null);
        _clock?.Controller?.Remove();
        _clock = null;
        _names = _copy = null;
        _round = 0;
        Children.Clear();
    }

    private void Rebuild()
    {
        Clear();
        if (!IsVisible || Names is not { Count: > 0 } names) return;
        switch (SupporterRoll.Motion(names.Count, SystemParameters.ClientAreaAnimation, Animations))
        {
            case SupporterMotion.Roll:
                _names = Row(names);
                _copy = Row(names);
                break;
            default:
                _index %= names.Count;
                _names = Row([names[_index]]);
                break;
        }
        Children.Add(_names);
        if (_copy is not null) Children.Add(_copy);
        LayOut();
        Hold();
    }

    /// <summary>"Mirabel ☕ · Teapot ☕": the cup belongs to every name alike, the dots stand between names.</summary>
    private StackPanel Row(IReadOnlyList<string> names)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < names.Count; i++)
        {
            row.Children.Add(new TextBlock { Text = names[i], Foreground = Foreground, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = i < names.Count - 1 ? " ☕  ·  " : " ☕", Foreground = Accent, VerticalAlignment = VerticalAlignment.Center });
        }
        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return row;
    }

    /// <summary>Middle of the line, and – when the length of a round changed – the roll again from where it is.</summary>
    private void LayOut()
    {
        if (_names is null || ActualWidth <= 0) return;
        foreach (UIElement row in Children) SetTop(row, Math.Round((ActualHeight - row.DesiredSize.Height) / 2));
        if (_copy is null) return;
        var round = SupporterRoll.Round(_names.DesiredSize.Width, ActualWidth);
        if (Math.Abs(round - _round) < 0.5) return;
        var at = _round > 0 ? -_offset.X : 0;
        _round = round;
        SetLeft(_copy, round);
        _names.RenderTransform = _copy.RenderTransform = _offset;
        var roll = new DoubleAnimation(0, -round, SupporterRoll.RoundTime(round)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(roll, 30);   // one pixel per frame: smooth, and next to nothing for the PC while you play
        _clock = roll.CreateClock();
        _offset.ApplyAnimationClock(TranslateTransform.XProperty, _clock);
        if (at > 0) _clock.Controller!.Seek(SupporterRoll.RoundTime(at % round), TimeSeekOrigin.BeginTime);
        Hold();
    }

    /// <summary>Stands still while the mouse is over it or the window is minimised; goes on from the same place after.</summary>
    private void Hold()
    {
        var hold = IsMouseOver || _window?.WindowState == WindowState.Minimized;
        if (hold) _clock?.Controller?.Pause();
        else _clock?.Controller?.Resume();
        _next.IsEnabled = !hold && _names is not null && _copy is null && Names.Count > 1;
    }

    private void NextName()
    {
        if (_names is not { } old) return;
        var fade = new DoubleAnimation(0, FadeTime);
        fade.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_names, old) || Names.Count == 0) return;   // rebuilt meanwhile
            _index = (_index + 1) % Names.Count;
            Children.Clear();
            _names = Row([Names[_index]]);
            _names.Opacity = 0;
            Children.Add(_names);
            LayOut();
            _names.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, FadeTime));
        };
        old.BeginAnimation(OpacityProperty, fade);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>Screen readers get the names once, as one text, not the moving pieces.</summary>
    private sealed class Peer(SupporterLine owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(SupporterLine);
        protected override string GetNameCore() => "Thank you to our supporters: " + string.Join(", ", owner.Names);
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        protected override bool IsControlElementCore() => true;
    }
}
