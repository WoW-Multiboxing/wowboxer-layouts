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
        IsVisibleChanged += (_, e) => { if (e.NewValue is true) Pulse(); };
    }

    /// <summary>When the card appears: the red glow swells three times, then stays softly lit.</summary>
    private void Pulse()
    {
        var blur = new DoubleAnimation(14, 30, TimeSpan.FromSeconds(0.7)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3) };
        var opacity = new DoubleAnimation(0.45, 0.95, TimeSpan.FromSeconds(0.7)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3) };
        Glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, blur);
        Glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, opacity);
    }
}
