using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.State;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Config;
using UsageCore.Model;

namespace UsageApp.Views;

/// <summary>
/// The options that lived only in <c>config\settings.json</c>, plus the theme
/// choice the top bar's toggle cannot make ("Use Windows setting"). Sections in
/// the rulebook's order (ui, "Settings"): Appearance, Preferences, the
/// product's own, Keyboard shortcuts. One Save and one Cancel (ui, "Dialogs").
/// The file stays the source: Save writes it through
/// <see cref="AppConfig.SaveSettings"/>, which keeps every other key.
/// </summary>
public static class SettingsDialog
{
    /// <param name="applyTheme">Applies a changed theme choice at once.</param>
    /// <param name="reread">Re-reads every agent, for a change that moves the numbers.</param>
    public static async Task ShowAsync(Window window, UiSettings ui, Action applyTheme, Action reread)
    {
        if (window.Content?.XamlRoot is null) return;
        var current = AppConfig.LoadSettings();
        var pinned = AppConfig.PinsUtcOffset();

        // Two columns, so nothing scrolls at the app's usual window size (ui, "Dialogs").
        var left = new StackPanel { Spacing = 18 };
        var right = new StackPanel { Spacing = 18 };
        var body = new Grid { ColumnSpacing = 36, RowSpacing = 18, Width = 860 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(left);
        Grid.SetColumn(right, 1);
        body.Children.Add(right);

        // ---- Appearance --------------------------------------------------------
        var theme = Choice("Theme", [("dark", "Dark"), ("light", "Light"), ("system", "Use Windows setting")], ui.Theme);
        left.Children.Add(Section("Appearance", Row(theme.Label, theme.Box)));

        // ---- Preferences -------------------------------------------------------
        var week = Choice("First day of the week", [("monday", "Monday"), ("sunday", "Sunday"), ("saturday", "Saturday")],
            current.WeekStartsOn.ToString().ToLowerInvariant());
        var follow = new CheckBox { Content = Ui.Text("Follow this PC's time zone", TextStyle.Small, 400, selectable: false), IsChecked = !pinned };
        OnyxCursor.Hand(follow);
        var offset = Number("Day boundary (hours from UTC)", current.LocalUtcOffsetHours, -12, 14, 0.5);
        offset.Box.IsEnabled = pinned;
        follow.Checked += (_, _) => offset.Box.IsEnabled = false;
        follow.Unchecked += (_, _) => offset.Box.IsEnabled = true;
        left.Children.Add(Section("Preferences", [
            Row(week.Label, week.Box),
            Row(offset.Label, offset.Box),
            follow], last: true));

        // ---- The app's own -----------------------------------------------------
        var idle = Number("Idle cutoff (minutes)", current.MaxIdleGapMinutes, 1, 600, 5);
        var slices = Number("Projects in each donut", current.ProjectDonutSlices, 1, 50, 1);
        right.Children.Add(Section("Runtime and projects",
            Row(idle.Label, idle.Box, "A pause longer than this is not counted as runtime."),
            Row(slices.Label, slices.Box, "Projects named in the Projects page's rings before Others.")));

        // ---- Keyboard shortcuts (a list of what exists) -------------------------
        var keys = new Grid { ColumnSpacing = 18, RowSpacing = 6 };
        keys.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        (string Keys, string What)[] shortcuts =
        [
            ("Alt+1 … Alt+4", "All agents, Claude Code, Codex, Antigravity"),
            ("Backspace, Alt+Left", "Back from a project or the full heat map"),
            ("Ctrl+F, /", "Search projects"),
            ("F5", "Refresh"),
            ("Ctrl+Plus, Ctrl+Minus, Ctrl+0", "Zoom in, out, reset"),
        ];
        for (var i = 0; i < shortcuts.Length; i++)
        {
            keys.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = Ui.Text(shortcuts[i].Keys, TextStyle.Small, 600, numeric: true);
            var w = Ui.Text(shortcuts[i].What, TextStyle.Small, 400, OnyxTheme.TextDimBrush);
            Grid.SetRow(k, i);
            Grid.SetRow(w, i);
            Grid.SetColumn(w, 1);
            keys.Children.Add(k);
            keys.Children.Add(w);
        }
        // Across both columns, so every description reads whole.
        var shortcutsSection = Section("Keyboard shortcuts", keys, last: true);
        shortcutsSection.BorderThickness = new Thickness(0, 1, 0, 0);
        shortcutsSection.Padding = new Thickness(0, 18, 0, 0);
        Grid.SetRow(shortcutsSection, 1);
        Grid.SetColumnSpan(shortcutsSection, 2);
        body.Children.Add(shortcutsSection);

        var dialog = new ContentDialog
        {
            Title = Ui.Text("Settings", TextStyle.H2, 620, selectable: false),
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = OnyxTheme.SurfaceBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = window.Content.XamlRoot,
            RequestedTheme = OnyxTheme.IsLight ? ElementTheme.Light : ElementTheme.Dark,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 960.0;
        // The agent's accent, not Windows' own, on Save and the check box.
        dialog.Resources["AccentButtonBackground"] = OnyxTheme.AccentDimBrush;
        dialog.Resources["AccentButtonBackgroundPointerOver"] = OnyxTheme.AccentFillBrush;
        dialog.Resources["AccentButtonBackgroundPressed"] = OnyxTheme.AccentFillBrush;
        dialog.Resources["AccentButtonForeground"] = OnyxTheme.AccentBrightBrush;
        dialog.Resources["AccentButtonForegroundPointerOver"] = OnyxTheme.AccentBrightBrush;
        dialog.Resources["AccentButtonForegroundPressed"] = OnyxTheme.AccentBrightBrush;
        dialog.Resources["AccentButtonBorderBrush"] = OnyxTheme.AccentGlowBrush;
        dialog.Resources["AccentButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        dialog.Resources["AccentButtonBorderBrushPressed"] = OnyxTheme.AccentBrush;
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            dialog.Resources[$"CheckBoxCheckBackgroundFillChecked{state}"] = OnyxTheme.AccentBrush;
            dialog.Resources[$"CheckBoxCheckBackgroundStrokeChecked{state}"] = OnyxTheme.AccentBrush;
        }
        dialog.Resources["ContentDialogTopOverlay"] = OnyxTheme.SurfaceBrush;
        dialog.Resources["ContentDialogBackground"] = OnyxTheme.SurfaceBrush;
        var applied = false;
        // Alt+S saves (rulebook: ui, "Keyboard").
        var save = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.S, Modifiers = Windows.System.VirtualKeyModifiers.Menu };
        save.Invoked += (_, e) => { e.Handled = true; dialog.Hide(); Apply(); };
        dialog.KeyboardAccelerators.Add(save);
        dialog.KeyboardAcceleratorPlacementMode = Microsoft.UI.Xaml.Input.KeyboardAcceleratorPlacementMode.Hidden;
        // Focus lands on the first field (ui, "Dialogs").
        dialog.Opened += (_, _) => theme.Box.Focus(FocusState.Programmatic);

        void Apply()
        {
            if (applied) return;
            applied = true;
            var newTheme = (string)((ComboBoxItem)theme.Box.SelectedItem).Tag;
            if (newTheme != ui.Theme)
            {
                ui.Theme = newTheme;
                ui.Save();
                applyTheme();
            }

            var newWeek = Enum.Parse<WeekStart>((string)((ComboBoxItem)week.Box.SelectedItem).Tag, ignoreCase: true);
            double? newOffset = follow.IsChecked == true ? null : Value(offset.Box, current.LocalUtcOffsetHours);
            var newIdle = Value(idle.Box, current.MaxIdleGapMinutes);
            var newSlices = (int)Math.Round(Value(slices.Box, current.ProjectDonutSlices));
            var numbersMove = newWeek != current.WeekStartsOn || newIdle != current.MaxIdleGapMinutes
                || pinned != newOffset.HasValue || (newOffset is { } o && o != current.LocalUtcOffsetHours);
            if (!numbersMove && newSlices == current.ProjectDonutSlices) return;
            try
            {
                AppConfig.SaveSettings(newOffset, newWeek, newIdle, newSlices);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                _ = Shell.ShowMessage(window, "Settings were not saved", ex.Message);
                return;
            }
            // All four reach the page through the parse's report (the donut's
            // count too), so every saved change is a re-read.
            reread();
        }

        if (await dialog.ShowAsync() == ContentDialogResult.Primary) Apply();
    }

    private static double Value(NumberBox box, double fallback) => double.IsFinite(box.Value) ? box.Value : fallback;

    private static Border Section(string title, UIElement row, bool last = false) => Section(title, [row], last);

    private static Border Section(string title, UIElement[] rows, bool last = false)
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(Ui.Caps(title));
        foreach (var row in rows) stack.Children.Add(row);
        return new Border
        {
            Child = stack,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1),
            Padding = new Thickness(0, 0, 0, last ? 0 : 18),
        };
    }

    private static Border Section(string title, UIElement a, UIElement b) => Section(title, [a, b]);

    /// <summary>A label at the left, the field at the right; an optional note under the label.</summary>
    private static Grid Row(string label, UIElement field, string? note = null)
    {
        var row = new Grid { ColumnSpacing = 18 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        left.Children.Add(Ui.Text(label, TextStyle.Small, 550, selectable: false));
        if (note is not null) left.Children.Add(Ui.Text(note, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true, selectable: false));
        row.Children.Add(left);
        Grid.SetColumn((FrameworkElement)field, 1);
        row.Children.Add(field);
        return row;
    }

    private static (string Label, ComboBox Box) Choice(string label, (string Key, string Text)[] options, string current)
    {
        var box = Controls.RangePicker.Menu();
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        foreach (var (key, text) in options)
            box.Items.Add(new ComboBoxItem { Content = text, Tag = key, FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Small) });
        box.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => o.Key == current));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, label);
        return (label, box);
    }

    private static (string Label, NumberBox Box) Number(string label, double value, double min, double max, double step)
    {
        var box = new NumberBox
        {
            Value = value,
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 4,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten,
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            // Not as tall as a row with a note under its label.
            VerticalAlignment = VerticalAlignment.Center,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, label);
        return (label, box);
    }
}
