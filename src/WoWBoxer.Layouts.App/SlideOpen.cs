using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WoWBoxer.Layouts.App;

/// <summary>
/// <c>app:SlideOpen.IsOpen</c>: shows an element by sliding it open (its height grows from 0 and it fades in) and hides it
/// the same way, then collapses it so it takes no room and cannot get the keyboard. Without animations (the app's
/// Animations setting or Windows' "Animation effects" off) it just shows or hides.
/// </summary>
public static class SlideOpen
{
    private static readonly Duration Time = new(TimeSpan.FromMilliseconds(180));

    public static readonly DependencyProperty IsOpenProperty =
        DependencyProperty.RegisterAttached("IsOpen", typeof(bool), typeof(SlideOpen), new PropertyMetadata(false, OnIsOpenChanged));

    public static bool GetIsOpen(DependencyObject d) => (bool)d.GetValue(IsOpenProperty);
    public static void SetIsOpen(DependencyObject d, bool value) => d.SetValue(IsOpenProperty, value);

    /// <summary>Set from the app's Animations setting (MainWindow); Windows' own setting is honoured too.</summary>
    public static Func<bool> Animate { get; set; } = () => true;

    private static void OnIsOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        var open = (bool)e.NewValue;
        if (el.LayoutTransform is not ScaleTransform scale || scale.IsFrozen)
        {
            scale = new ScaleTransform(1, open ? 1 : 0);
            el.LayoutTransform = scale;
        }
        var animate = Animate() && SystemParameters.ClientAreaAnimation && el.IsLoaded;
        if (!animate)
        {
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            el.BeginAnimation(UIElement.OpacityProperty, null);
            scale.ScaleY = open ? 1 : 0;
            el.Opacity = open ? 1 : 0;
            el.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        if (open) el.Visibility = Visibility.Visible;
        var grow = new DoubleAnimation(open ? 1 : 0, Time) { EasingFunction = ease };
        if (!open)
            grow.Completed += (_, _) =>
            {
                if (!GetIsOpen(el)) el.Visibility = Visibility.Collapsed;
            };
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(open ? 1 : 0, Time) { EasingFunction = ease });
    }
}
