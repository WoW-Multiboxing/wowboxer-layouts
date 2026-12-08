using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace WoWBoxer.Layouts.App.Views;

/// <summary>The "Keep WoWBoxer free and updated" card in Setup (see MainViewModel.Support).</summary>
public partial class SupportCardView : UserControl
{
    public SupportCardView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, e) => { if (e.NewValue is true) Pulse(); else StopPulse(); };
    }

    /// <summary>While the card is on screen its red glow swells and fades slowly (stops when it is hidden or in the tray).</summary>
    private void Pulse()
    {
        var blur = new DoubleAnimation(20, 40, TimeSpan.FromSeconds(1.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        var opacity = new DoubleAnimation(0.6, 1.0, TimeSpan.FromSeconds(1.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        Glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, blur);
        Glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, opacity);
    }

    private void StopPulse()
    {
        Glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, null);
        Glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, null);
    }
}
