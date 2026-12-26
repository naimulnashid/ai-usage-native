using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.Theme;
using UsageCore.View;

namespace UsageApp.Controls;

/// <summary>
/// The range picker in a daily chart's panel head: Last 30 days (the
/// default), Last 60 days, All days. One per chart - a control inside a panel
/// changes that panel only. Every page load starts at 30 days.
/// </summary>
public static class RangePicker
{
    /// <summary>The per-model charts' choices.</summary>
    public static readonly DayRange[] ModelRanges = [DayRange.Last30, DayRange.Last60, DayRange.All];

    /// <summary>Daily spend by project's: a quarter rather than two months, since projects move slower than models.</summary>
    public static readonly DayRange[] ProjectRanges = [DayRange.Last30, DayRange.Last90, DayRange.All];

    public static ComboBox Create(string automationName, Action<DayRange> onChange, DayRange initial = DayRange.Last30, DayRange[]? options = null)
    {
        options ??= ModelRanges;
        var box = Menu();
        foreach (var range in options)
        {
            box.Items.Add(new ComboBoxItem { Content = DayRanges.Label(range), Tag = range, FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Small) });
        }
        box.SelectedIndex = Math.Max(0, Array.IndexOf(options, initial));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: DayRange range }) onChange(range);
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, automationName);
        return box;
    }

    /// <summary>An empty drop-down in the range menu's style, for any short list of choices (the Projects sort).</summary>
    public static ComboBox Menu()
    {
        var box = new ComboBox
        {
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            FontWeight = OnyxFonts.Weight(550),
            Foreground = OnyxTheme.TextDimBrush,
            Background = OnyxTheme.SurfaceBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            Padding = new Thickness(12, 5, 8, 5),
            MinHeight = 0,
            MinWidth = 0,
        };
        box.Resources["ComboBoxBackgroundPointerOver"] = OnyxTheme.SurfaceBrush;
        box.Resources["ComboBoxBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        box.Resources["ComboBoxForegroundPointerOver"] = OnyxTheme.TextBrush;
        box.Resources["ComboBoxBackgroundPressed"] = OnyxTheme.SurfaceBrush;
        box.Resources["ComboBoxBorderBrushPressed"] = OnyxTheme.AccentBrush;
        box.Resources["ComboBoxDropDownBackground"] = OnyxTheme.PopoverBrush;
        box.Resources["ComboBoxDropDownBorderBrush"] = OnyxTheme.BorderStrongBrush;
        OnyxCursor.Hand(box);
        return Ui.Options(box);
    }
}
