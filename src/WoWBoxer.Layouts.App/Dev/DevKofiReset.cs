using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using WoWBoxer.Layouts.App.ViewModels;

namespace WoWBoxer.Layouts.App.Dev;

/// <summary>
/// The small reset arrow right of "Support" in WoWBoxer Dev's title bar, for testing the Ko-fi card: seen only while the
/// mouse is on it or on Support (or it has the keyboard focus). It asks, then shows the card again
/// (<see cref="Core.SupportCard.ResetAndShow"/>). The Dev folder is only compiled into the Dev flavour.
/// </summary>
internal static class DevKofiReset
{
    private const string Question =
        "This takes back \"I've already supported WoWBoxer\" and shows the Ko-fi card in Setup now.\n\n" +
        "Nothing else is reset, and the normal WoWBoxer is not touched.";

    /// <summary>Puts the arrow in the empty gap right of the Support button, so nothing in the title bar moves.</summary>
    public static void AddTo(Button support, Window owner, MainViewModel vm)
    {
        var bar = (DockPanel)support.Parent;
        var gap = support.Margin.Right;
        support.Margin = new Thickness(support.Margin.Left, support.Margin.Top, 0, support.Margin.Bottom);

        var arrow = new Button
        {
            Width = gap,
            Height = 26,
            Opacity = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = "Show the Ko-fi card again (Dev only)",
            FocusVisualStyle = (Style)owner.FindResource("GoldFocus"),
            Template = Template(),
        };
        AutomationProperties.SetAutomationId(arrow, "DevKofiReset");
        AutomationProperties.SetName(arrow, "Show the Ko-fi card again (Dev only)");
        WindowChrome.SetIsHitTestVisibleInChrome(arrow, true);
        DockPanel.SetDock(arrow, Dock.Right);
        bar.Children.Insert(bar.Children.IndexOf(support), arrow);   // docked first = right of Support

        void Update() => arrow.Opacity = arrow.IsMouseOver || support.IsMouseOver || arrow.IsKeyboardFocused ? 1 : 0;
        foreach (var part in new[] { arrow, support })
        {
            part.MouseEnter += (_, _) => Update();
            part.MouseLeave += (_, _) => Update();
        }
        arrow.IsKeyboardFocusedChanged += (_, _) => Update();

        arrow.Click += (_, _) =>
        {
            if (!PromptWindow.Confirm(owner, "Show the Ko-fi card again?", Question, "Show it again", "Cancel")) return;
            vm.SelectedTab = AppTab.Setup;   // the card lives there
            vm.Support.ResetAndShow();
            vm.Status.Report(Win32.StatusLevel.Info, "Dev: \"I've already supported WoWBoxer\" was taken back and the Ko-fi card is shown again.");
        };
    }

    /// <summary>A round arrow in the DEV badge's teal; the whole gap takes the mouse.</summary>
    private static ControlTemplate Template()
    {
        var icon = new FrameworkElementFactory(typeof(Path));
        icon.SetValue(Path.DataProperty, Geometry.Parse("M2.2,2.6 A5,5 0 1 1 1,6 M2.2,0 V2.9 H5.1"));
        icon.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromRgb(0x2B, 0xB5, 0xA8)));
        icon.SetValue(Shape.StrokeThicknessProperty, 1.5);
        icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var area = new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        area.AppendChild(icon);
        return new ControlTemplate(typeof(Button)) { VisualTree = area };
    }
}
