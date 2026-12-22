using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Config;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;

namespace UsageApp.Views;

/// <summary>
/// What each model is priced at, and the one place a price or a colour is set.
/// </summary>
/// <remarks>
/// <para>A model the rate card has never heard of - a new release, which turns
/// up in the transcripts before the card is updated - is listed as UNPRICED
/// with a "Set price" button. The rate goes into the app's own settings file
/// (<see cref="ModelSettings"/>), wins over the card, and reaches every figure
/// through a fresh parse, archived days included.</para>
/// <para>The same editor picks a model's colour from the agent's own shades.
/// That changes nothing but the view, so it saves and redraws at once.</para>
/// </remarks>
public static class ModelPrices
{
    public const string Subtitle = "USD per million tokens.";

    public static UIElement Table(PageContext ctx, IReadOnlyDictionary<string, UsageCell> perModel, IReadOnlyDictionary<string, ModelRateInfo>? rates)
    {
        var meta = ctx.State.Meta;
        var settings = ModelSettings.Load(meta.Id);
        var byDefault = perModel.Keys
            .Select(model => (Model: model, Info: rates?.GetValueOrDefault(model) ?? new ModelRateInfo(null, RateSource.None, null, false)))
            // Dearest first, like every legend; equal prices fall back to the ramp.
            .OrderByDescending(r => r.Info.Rate?.Output ?? -1)
            .ThenBy(r => r.Model, ModelColors.PriceDescending)
            .ToList();
        var infoOf = byDefault.ToDictionary(r => r.Model, r => r.Info, StringComparer.Ordinal);
        var rows = ModelSettings.Arrange(byDefault.Select(r => r.Model), settings.Order)
            .Select(model => (Model: model, Info: infoOf[model]))
            .ToList();
        if (rows.Count == 0) return Ui.Text("No models found.", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);

        var columns = new List<Column> { new("Model"), new("Input") };
        if (meta.HasCacheWrites)
        {
            columns.Add(new Column("Write 5m"));
            columns.Add(new Column("Write 1h"));
        }
        columns.Add(new Column(meta.CacheReadLabel));
        columns.Add(new Column("Output"));
        columns.Add(new Column(""));
        var table = new DataTable(columns);
        // The order is a view preference, like a colour: saved and redrawn, no parse.
        table.EnableReorder((from, to) =>
        {
            var order = rows.Select(r => r.Model).ToList();
            var moved = order[from];
            order.RemoveAt(from);
            order.Insert(to, moved);
            SaveOrder(ctx, order);
        });

        static string Price(double? value) => value is { } v ? "$" + Rate(v) : "—";
        foreach (var (model, info) in rows)
        {
            var rate = info.Rate;
            var cells = new List<UIElement?>
            {
                DataTable.ModelCell(model, info.Source == RateSource.None),
                DataTable.Cell(Price(rate?.Input)),
            };
            if (meta.HasCacheWrites)
            {
                cells.Add(DataTable.Cell(Price(rate?.CacheWrite5m)));
                cells.Add(DataTable.Cell(Price(rate?.CacheWrite1h)));
            }
            cells.Add(DataTable.Cell(Price(rate?.CacheRead)));
            cells.Add(DataTable.Cell(Price(rate?.Output)));

            var edit = Ui.Button(info.Source == RateSource.None ? "Set price" : "Edit", padding: new Thickness(13, 5, 13, 5));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(edit, $"{(info.Source == RateSource.None ? "Set price" : "Edit")} {Format.Model(model)}");
            edit.Flyout = Editor(ctx, model, info);
            cells.Add(edit);
            table.AddRow(cells);
        }

        // The rates alone no longer give the cost when a model has a long-context
        // tier, so it is said under them - once per rule, naming its models.
        var tiers = rows
            .Where(r => r.Info.Rate?.LongContext is not null)
            .GroupBy(r => r.Info.Rate!.LongContext!)
            .ToList();
        // Nor do they when the price has changed or is about to: earlier days keep theirs.
        var dated = rows.Where(r => r.Info.Schedule is not null).ToList();
        if (tiers.Count == 0 && dated.Count == 0 && settings.Order.Count == 0) return table.Build();
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(table.Build());
        foreach (var tier in tiers)
        {
            stack.Children.Add(Ui.Text(LongContextSentence(tier.Key, tier.Select(r => Format.Model(r.Model)).ToList()), TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true));
        }
        foreach (var (model, info) in dated)
        {
            stack.Children.Add(Ui.Text(ScheduleSentence(Format.Model(model), info.Schedule!), TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true));
        }
        if (settings.Order.Count > 0)
        {
            var reset = Ui.Button("Default order", padding: new Thickness(13, 6, 13, 6));
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Click += (_, _) => SaveOrder(ctx, []);
            stack.Children.Add(reset);
        }
        return stack;
    }

    private static void SaveOrder(PageContext ctx, IReadOnlyList<string> order)
    {
        try
        {
            ModelSettings.SaveOrder(ctx.State.Meta.Id, order);
            ctx.Redraw();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _ = Shell.ShowMessage(ctx.Window, "The order was not saved", ex.Message);
        }
    }

    /// <summary>"GPT-5.6 Sol and GPT-6.1 Sol: a request whose prompt is over 272K tokens is billed at ..."</summary>
    public static string LongContextSentence(LongContextRule rule, IReadOnlyList<string> models)
    {
        var above = rule.AboveInputTokens >= 1000 ? $"{Rate(rule.AboveInputTokens / 1000d)}K" : rule.AboveInputTokens.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var names = models.Count > 1 ? $"{string.Join(", ", models.Take(models.Count - 1))} and {models[^1]}" : models[0];
        return $"{names}: a request whose prompt is over {above} tokens is billed at {Rate(rule.InputMultiplier)}× the input and cache rates and {Rate(rule.OutputMultiplier)}× output.";
    }

    /// <summary>"GPT-5.6 Sol: $4 input, $0.4 cached, $20 output until 21 Nov 2026; $5, $0.5, $30 from 22 Nov 2026. Each day is priced at its own rate."</summary>
    public static string ScheduleSentence(string model, IReadOnlyList<DatedRate> schedule)
    {
        static string Three(ModelRate r) => $"${Rate(r.Input)}, ${Rate(r.CacheRead)}, ${Rate(r.Output)}";
        var first = schedule[0].Rate;
        var until = Dates.ToKey(Dates.ToDate(schedule[1].From).AddDays(-1));
        var later = string.Join("; ", schedule.Skip(1).Select(c => $"{Three(c.Rate)} from {Format.DateStamp(c.From)}"));
        return $"{model}: ${Rate(first.Input)} input, ${Rate(first.CacheRead)} cached, ${Rate(first.Output)} output until {Format.DateStamp(until)}; {later}. Each day is priced at its own rate.";
    }

    /// <summary>Up to four decimals, no trailing zeros: 0.175, 3.75, 25.</summary>
    private static string Rate(double value) => Math.Round(value, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The editor behind a row's Edit button: name, price and colour, saved
    /// together by one Save.
    /// </summary>
    /// <remarks>
    /// Clicking outside closes it only while nothing has been changed; once
    /// something has, only Save or Cancel do, so a stray click cannot throw an
    /// edit away. Built afresh on every opening, so a cancelled edit is gone.
    /// </remarks>
    private static Flyout Editor(PageContext ctx, string model, ModelRateInfo info)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.BackgroundProperty, OnyxTheme.PopoverBrush));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, OnyxTheme.BorderStrongBrush));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(22, 20, 22, 20)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(Ui.RadiusSmall)));
        style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 720d));
        flyout.FlyoutPresenterStyle = style;

        Func<bool> isDirty = () => false;
        var closingOnPurpose = false;
        flyout.Opening += (_, _) =>
        {
            closingOnPurpose = false;
            flyout.Content = EditorContent(ctx, model, info, Close, out isDirty);
        };
        flyout.Closing += (_, e) =>
        {
            if (!closingOnPurpose && isDirty()) e.Cancel = true;
        };
        return flyout;

        void Close()
        {
            closingOnPurpose = true;
            flyout.Hide();
        }
    }

    private static StackPanel EditorContent(PageContext ctx, string model, ModelRateInfo info, Action close, out Func<bool> isDirty)
    {
        var meta = ctx.State.Meta;
        var provider = meta.Id;
        var root = new StackPanel { Spacing = 14 };
        var error = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;
        void Fail(Exception ex)
        {
            error.Text = ex.Message;
            error.Visibility = Visibility.Visible;
        }

        var small = new Thickness(13, 6, 13, 6);
        var settings = ModelSettings.Load(provider);

        // ---- Name ------------------------------------------------------------
        // A label only: the rate card, the archive and every setting stay keyed
        // by the model string, which the price heading below still shows.
        root.Children.Add(Ui.Text("Name", TextStyle.Small, 600, OnyxTheme.TextDimBrush));
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var initialName = Format.Model(model);
        var nameBox = new TextBox
        {
            Width = 260,
            Text = initialName,
            PlaceholderText = Format.DefaultModel(model),
            MaxLength = ModelSettings.MaxNameLength,
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameBox, "Display name");
        nameRow.Children.Add(nameBox);
        if (settings.Names.ContainsKey(model))
        {
            // Puts the built-in name back in the field; Save makes it stick.
            var defaultName = Ui.Button("Default name", padding: small);
            defaultName.Click += (_, _) => nameBox.Text = Format.DefaultModel(model);
            nameRow.Children.Add(defaultName);
        }
        root.Children.Add(nameRow);

        // ---- Price -----------------------------------------------------------
        var priceHead = Ui.Text($"Price for {model}, USD per million tokens", TextStyle.Small, 600, OnyxTheme.TextDimBrush);
        priceHead.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(priceHead);
        var fields = new List<(string Key, NumberBox Box, double Initial)>();
        // A NumberBox commits its text to Value only on Enter or losing focus,
        // and a click outside can come first: typing counts as a change on its own.
        var typedIn = new HashSet<NumberBox>();
        var fieldRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        (string Key, string Label, double? Value)[] specs = meta.HasCacheWrites
            ?
            [
                ("input", "Input", info.Rate?.Input), ("cacheWrite5m", "Write 5m", info.Rate?.CacheWrite5m),
                ("cacheWrite1h", "Write 1h", info.Rate?.CacheWrite1h), ("cacheRead", meta.CacheReadLabel, info.Rate?.CacheRead),
                ("output", "Output", info.Rate?.Output),
            ]
            : [("input", "Input", info.Rate?.Input), ("cacheRead", meta.CacheReadLabel, info.Rate?.CacheRead), ("output", "Output", info.Rate?.Output)];
        foreach (var (key, label, value) in specs)
        {
            var box = new NumberBox
            {
                Width = 112,
                Minimum = 0,
                Maximum = ModelSettings.MaxRate,
                Value = value ?? double.NaN,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
                FontFamily = OnyxFonts.Sans,
                FontSize = OnyxText.Size(TextStyle.Small),
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"{label} rate");
            box.Loaded += (_, _) =>
            {
                if (FindChild<TextBox>(box) is not { } inner) return;
                var shown = inner.Text;
                inner.TextChanged += (_, _) =>
                {
                    if (inner.Text != shown) typedIn.Add(box);
                };
            };
            var column = new StackPanel { Spacing = 5 };
            column.Children.Add(Ui.Caps(label));
            column.Children.Add(box);
            fieldRow.Children.Add(column);
            fields.Add((key, box, value ?? double.NaN));
        }
        root.Children.Add(fieldRow);

        static bool Same(double a, double b) => (double.IsNaN(a) && double.IsNaN(b)) || a == b;
        bool PriceChanged() => fields.Any(f => !Same(f.Box.Value, f.Initial));

        // A rate the editor does not show - cache writes, for an agent that hides
        // that column - keeps its current value rather than being saved as 0.
        double Field(string key) => fields.FirstOrDefault(f => f.Key == key).Box?.Value ?? key switch
        {
            "cacheWrite5m" => info.Rate?.CacheWrite5m ?? 0,
            "cacheWrite1h" => info.Rate?.CacheWrite1h ?? 0,
            _ => 0,
        };

        var priceActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (meta.HasCacheWrites)
        {
            var fill = Ui.Button("Cache rates from input", padding: small);
            fill.Click += (_, _) =>
            {
                var input = Field("input");
                if (double.IsNaN(input) || input < 0)
                {
                    Fail(new ArgumentException("Enter an input rate first."));
                    return;
                }
                // The usual multipliers off base input.
                foreach (var (key, box, _) in fields)
                {
                    if (key == "cacheWrite5m") box.Value = Math.Round(input * 1.25, 4);
                    if (key == "cacheWrite1h") box.Value = Math.Round(input * 2, 4);
                    if (key == "cacheRead") box.Value = Math.Round(input * 0.1, 4);
                }
            };
            priceActions.Children.Add(fill);
        }
        if (info.Source == RateSource.Custom)
        {
            // Acts at once, like a delete: it saves nothing else from the editor.
            var reset = Ui.Button(info.OnCard ? "Reset to rate card" : "Remove price", padding: small);
            reset.Click += (_, _) =>
            {
                try
                {
                    ModelSettings.Save(provider, model, clearRate: true);
                    close();
                    _ = ctx.State.RefreshAsync(provider);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    Fail(ex);
                }
            };
            priceActions.Children.Add(reset);
        }
        if (priceActions.Children.Count > 0) root.Children.Add(priceActions);

        // ---- Colour ----------------------------------------------------------
        var colourHead = Ui.Text("Colour", TextStyle.Small, 600, OnyxTheme.TextDimBrush);
        colourHead.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(colourHead);
        var chosen = settings.Colors.GetValueOrDefault(model);
        // What Save will write: a shade, or null for the default.
        var picked = chosen;
        var palette = ModelColors.Palettes[provider];
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var swatchButtons = new List<(Button Button, string Shade, string Name)>();
        for (var i = 0; i < palette.Count; i++)
        {
            var shade = palette[i];
            var swatch = new Button
            {
                Width = 30,
                Height = 30,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                // Stored as the dark shade; drawn as the theme's twin of it.
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(AgentTheme.PaletteShade(shade)),
                BorderThickness = new Thickness(2),
            };
            OnyxCursor.Hand(swatch);
            swatch.Resources["ButtonBackgroundPointerOver"] = swatch.Background;
            swatch.Resources["ButtonBackgroundPressed"] = swatch.Background;
            swatch.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.TextDimBrush;
            var position = i == 0 ? ", deepest" : i == palette.Count - 1 ? ", lightest" : "";
            swatch.Click += (_, _) => Pick(shade);
            swatches.Children.Add(swatch);
            swatchButtons.Add((swatch, shade, $"Shade {i + 1} of {palette.Count}{position}"));
        }
        root.Children.Add(swatches);
        void Pick(string? shade)
        {
            picked = shade;
            var current = picked ?? ModelColors.Hex(model);
            foreach (var (button, shadeOf, name) in swatchButtons)
            {
                var selected = string.Equals(shadeOf, current, StringComparison.OrdinalIgnoreCase);
                button.BorderBrush = selected ? OnyxTheme.TextBrush : OnyxTheme.TransparentBrush;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name + (selected ? ", selected" : ""));
            }
        }
        Pick(chosen);

        if (chosen is not null)
        {
            var reset = Ui.Button("Default colour", padding: small);
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Click += (_, _) => Pick(null);
            root.Children.Add(reset);
        }
        var note = Ui.Text("Deeper shades usually mean dearer models — the charts stack the dearest at the bottom.", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true);
        root.Children.Add(note);
        root.Children.Add(error);

        // ---- Save / Cancel ---------------------------------------------------
        bool NameChanged() => nameBox.Text.Trim() != initialName;
        bool ColourChanged() => !string.Equals(picked, chosen, StringComparison.OrdinalIgnoreCase);
        isDirty = () => NameChanged() || PriceChanged() || typedIn.Count > 0 || ColourChanged();

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0) };
        var save = Ui.Button("Save", primary: true, padding: small);
        save.Click += (_, _) => Save();
        nameBox.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            Save();
        };
        actions.Children.Add(save);
        var cancel = Ui.Button("Cancel", padding: small);
        cancel.Click += (_, _) => close();
        actions.Children.Add(cancel);
        root.Children.Add(actions);

        void Save()
        {
            var priceChanged = PriceChanged();
            if (priceChanged && fields.Any(f => double.IsNaN(f.Box.Value) || f.Box.Value < 0))
            {
                Fail(new ArgumentException("Every rate needs a number, 0 or more."));
                return;
            }
            // Blank, or the built-in name typed back, is a reset rather than a copy of it.
            var text = nameBox.Text.Trim();
            var name = text.Length == 0 || text == Format.DefaultModel(model) ? null : text;
            var nameChanged = NameChanged();
            var colourChanged = ColourChanged();
            try
            {
                // One write, so a bad value saves nothing rather than half the edit.
                var saved = ModelSettings.Save(
                    provider, model,
                    rate: priceChanged ? new ModelRate(Field("input"), Field("cacheWrite5m"), Field("cacheWrite1h"), Field("cacheRead"), Field("output")) : null,
                    color: colourChanged ? picked : null,
                    clearColor: colourChanged && picked is null,
                    name: nameChanged ? name : null,
                    clearName: nameChanged && name is null);
                AgentTheme.SetModelSettings(saved);
                close();
                // A price changes the figures, so it needs a parse; a name or a
                // colour only the view.
                if (priceChanged) _ = ctx.State.RefreshAsync(provider);
                else ctx.Redraw();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Fail(ex);
            }
        }

        return root;
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}
