using System.Windows;
using System.Windows.Controls;

namespace WoWBoxer.Layouts.App.Views;

/// <summary>Discord, YouTube, website and Ko-fi icon links (status bar: small icons; About: with labels).</summary>
public partial class CommunityBar : UserControl
{
    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(nameof(IconSize), typeof(double), typeof(CommunityBar), new PropertyMetadata(15.0));
    public static readonly DependencyProperty ShowLabelsProperty = DependencyProperty.Register(nameof(ShowLabels), typeof(bool), typeof(CommunityBar), new PropertyMetadata(false));

    /// <summary>The Ko-fi heart (off in Help, which keeps to getting help).</summary>
    public static readonly DependencyProperty ShowSupportProperty = DependencyProperty.Register(nameof(ShowSupport), typeof(bool), typeof(CommunityBar), new PropertyMetadata(true));

    public CommunityBar() => InitializeComponent();

    public bool ShowSupport { get => (bool)GetValue(ShowSupportProperty); set => SetValue(ShowSupportProperty, value); }

    public double IconSize { get => (double)GetValue(IconSizeProperty); set => SetValue(IconSizeProperty, value); }
    public bool ShowLabels { get => (bool)GetValue(ShowLabelsProperty); set => SetValue(ShowLabelsProperty, value); }
}
