using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WoWBoxer.Layouts.Core;
using WoWBoxer.Layouts.Win32;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// Live previews (Settings › Experimental, off by default): a small always-on-top WoWBoxer window with DWM thumbnails of
/// the chosen clients, each with its name and a border in its class colour. View only: it never takes the focus
/// (WS_EX_NOACTIVATE), a click on a picture does nothing, and the game windows are never activated, moved or read. It
/// can be dragged to another place, which is kept.
/// </summary>
public sealed class PreviewWindow : Window
{
    public const double TileWidth = 220;
    private const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080, GWL_EXSTYLE = -20;

    private readonly Canvas _canvas = new();
    private readonly Dictionary<nint, nint> _thumbs = [];   // source window → thumbnail
    private readonly Action<double, double> _moved;
    private Point? _dragFrom;

    public PreviewWindow(double? left, double? top, Action<double, double> moved)
    {
        _moved = moved;
        Title = "WoWBoxer live previews";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0E, 0x14));
        Content = _canvas;
        SizeToContent = SizeToContent.Manual;
        Width = TileWidth + 20;
        Height = 180;
        var work = SystemParameters.WorkArea;
        Left = left ?? work.Right - Width - 16;
        Top = top ?? work.Top + 16;
        ToolTip = "Live previews – view only. Drag to move.";
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(h, GWL_EXSTYLE, GetWindowLongPtr(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        };
        Closed += (_, _) => Clear();
    }

    /// <summary>Shows these clients (source window, tile). Thumbnails are made once per window; sizes follow each call.</summary>
    public void Update(IReadOnlyList<(nint Window, PreviewTile Tile)> clients)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0) return;
        foreach (var gone in _thumbs.Keys.Where(k => clients.All(c => c.Window != k)).ToList())
        {
            Thumbnails.Unregister(_thumbs[gone]);
            _thumbs.Remove(gone);
        }
        var tiles = new List<PreviewTile>();
        foreach (var (window, tile) in clients)
        {
            if (!_thumbs.TryGetValue(window, out var thumb))
            {
                thumb = Thumbnails.Register(handle, window);
                if (thumb == 0) continue;
                _thumbs[window] = thumb;
            }
            var size = Thumbnails.SourceSize(thumb);
            tiles.Add(tile with { SourceWidth = size?.Width ?? 4, SourceHeight = size?.Height ?? 3 });
        }
        var shown = clients.Where(c => _thumbs.ContainsKey(c.Window)).ToList();
        var (pictures, width, height) = PreviewLayout.Arrange(tiles, (int)TileWidth);
        Width = width;
        Height = height;
        _canvas.Children.Clear();
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        for (var i = 0; i < shown.Count; i++)
        {
            var p = pictures[i];
            var tile = tiles[i];
            var frame = new Border
            {
                Width = p.Width + 2 * PreviewLayout.Border,
                Height = p.Height + 2 * PreviewLayout.Border,
                BorderThickness = new Thickness(PreviewLayout.Border),
                BorderBrush = WowClasses.FromToken(tile.ClassId)?.Brush ?? WowClasses.Automatic.Brush,
                CornerRadius = new CornerRadius(2),
            };
            Canvas.SetLeft(frame, p.X - PreviewLayout.Border);
            Canvas.SetTop(frame, p.Y - PreviewLayout.Border);
            _canvas.Children.Add(frame);
            var label = new TextBlock
            {
                Text = tile.Label,
                Width = p.Width,
                FontSize = 11.5,
                Foreground = WowClasses.FromToken(tile.ClassId)?.Brush ?? (Brush)FindResource("ParchmentBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            Canvas.SetLeft(label, p.X);
            Canvas.SetTop(label, p.Bottom + PreviewLayout.Border + 1);
            _canvas.Children.Add(label);
            var device = new PixelRect((int)Math.Round(p.X * scale), (int)Math.Round(p.Y * scale), (int)Math.Round(p.Width * scale), (int)Math.Round(p.Height * scale));
            Thumbnails.Show(_thumbs[shown[i].Window], device);
        }
    }

    private void Clear()
    {
        foreach (var t in _thumbs.Values) Thumbnails.Unregister(t);
        _thumbs.Clear();
    }

    // Dragging moves this window only. It never activates it (no focus is taken from the game).
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _dragFrom = e.GetPosition(this);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragFrom is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
        var now = e.GetPosition(this);
        Left += now.X - from.X;
        Top += now.Y - from.Y;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_dragFrom is null) return;
        _dragFrom = null;
        ReleaseMouseCapture();
        _moved(Left, Top);
        e.Handled = true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint h, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint h, int index, nint value);
}
