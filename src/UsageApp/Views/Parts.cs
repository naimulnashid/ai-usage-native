using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using UsageApp.Charting;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;
using Column = UsageApp.Controls.Column;

namespace UsageApp.Views;

/// <summary>Pieces more than one page draws.</summary>
public static class Parts
{
    public const string RuntimeTip =
        "Runtime = the sum of gaps between consecutive messages in a session, excluding any gap longer than the idle cutoff (maxIdleGapMinutes in settings.json, 30 minutes by default). It measures active session time, not inference time, so it includes your own reading and typing and drops long idle stretches.";

    public const string ReasoningTip =
        "Reasoning tokens are already counted inside Output and billed at the output rate — they are shown separately, not added on top. That is why the columns do not sum to the total.";

    public static (string, string) Runtime => ("About runtime", RuntimeTip);


    /* ------------------------------------------------------------ Headline */

    /// <summary>The headline card's three columns: the money figure, total tokens, total runtime.</summary>
    public static Grid HeadlineGrid(ProviderMeta meta, double cost, IReadOnlyList<UIElement> costExtras, (string Value, string Sub) tokens, (string Value, string Sub) runtime, UsageCell combined)
    {
        var grid = new Grid { ColumnSpacing = 44 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var first = new StackPanel();
        var label = Ui.Caps(meta.CostLabel);
        label.Margin = new Thickness(0, 0, 0, 10);
        first.Children.Add(label);
        var costText = Format.Usd(cost);
        // The hero figure is accent-bright (Onyx: tokens, "Type"), with no glow:
        // the composition glow drew a stale, sharp outline once the figure was sized.
        var value = Ui.Text(costText, TextStyle.Hero, 680, OnyxTheme.AccentBrightBrush, -0.035, numeric: true);
        value.LineHeight = 0;
        CountUp.Apply(value, cost, v => Format.Usd(v));
        first.Children.Add(value);
        foreach (var extra in costExtras) first.Children.Add(extra);
        grid.Children.Add(first);

        var tokensCol = SideColumn("Total tokens", null, CountUp.Apply(SideValue(), combined.TotalTokens, Format.Tokens), tokens.Sub);
        Grid.SetColumn(tokensCol, 1);
        grid.Children.Add(tokensCol);
        var runtimeCol = SideColumn("Total runtime", RuntimeTip, CountUp.Apply(SideValue(), combined.RuntimeSeconds, Format.Duration), runtime.Sub);
        Grid.SetColumn(runtimeCol, 2);
        grid.Children.Add(runtimeCol);

        // The figure is the hero style, and shrinks to its own column when its
        // length would not fit there, never grows past it (Onyx: ui, "Font
        // sizes are fixed"). The column, not the grid minus a reserve: the
        // three columns are fixed star shares (1.35 : 1 : 1), so the first is a
        // known part of the grid; the reserve form ellipsised the total on a
        // narrow window ("$86....").
        grid.SizeChanged += (_, e) =>
        {
            var columns = e.NewSize.Width - 2 * 44;
            var fit = columns * 1.35 / 3.35 / (costText.Length * 0.58);
            value.FontSize = Math.Max(OnyxText.Size(TextStyle.H1), Math.Min(OnyxText.Size(TextStyle.Hero), fit));
            value.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            value.LineHeight = value.FontSize * 1.02;
            foreach (var column in new[] { tokensCol, runtimeCol })
            {
                if (column.Children[1] is not TextBlock side) continue;
                var sideFit = columns / 3.35 / (Math.Max(side.Text.Length, 6) * 0.58);
                side.FontSize = Math.Max(OnyxText.Size(TextStyle.H2), Math.Min(OnyxText.Size(TextStyle.Stat), sideFit));
            }
        };
        return grid;
    }

    private static TextBlock SideValue() => Ui.Text("", TextStyle.Stat, 620, OnyxTheme.TextBrush, -0.02, numeric: true);

    private static StackPanel SideColumn(string label, string? tip, TextBlock value, string sub)
    {
        var column = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        head.Children.Add(Ui.Caps(label));
        if (tip is not null) head.Children.Add(Ui.InfoTip($"About {label.ToLowerInvariant()[6..]}", tip));
        column.Children.Add(head);
        column.Children.Add(value);
        var subText = Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextFaintBrush, wrap: true);
        subText.Margin = new Thickness(0, 6, 0, 0);
        column.Children.Add(subText);
        return column;
    }

    public static TextBlock HeadlineMeta(string text)
    {
        var meta = Ui.Text(text, TextStyle.Body, 400, OnyxTheme.TextDimBrush, wrap: true);
        meta.Margin = new Thickness(0, 14, 0, 0);
        return meta;
    }

    /* ------------------------------------------------- All agents: split */

    /// <summary>An agent's colour as the current theme draws it: its own accent, which is how it is known everywhere else.</summary>
    public static Windows.UI.Color AgentColor(ProviderId id)
    {
        var meta = Providers.Get(id);
        return AgentTheme.Stored(OnyxTheme.IsLight ? meta.AccentLight : meta.Accent);
    }

    /// <summary>
    /// Under a combined total: each agent's mark, spend and share, so a sum of
    /// unlike figures never stands alone. Largest first.
    /// </summary>
    public static UIElement AgentSplit(IReadOnlyList<AgentShare> shares)
    {
        var total = shares.Sum(a => a.Combined.CostUsd);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 22, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var share in shares.Where(a => a.Combined.CostUsd > 0 || a.Combined.TotalTokens > 0).OrderByDescending(a => a.Combined.CostUsd))
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            item.Children.Add(AgentMark.Create(share.Provider, 18));
            var value = Ui.Text(Format.Usd(share.Combined.CostUsd), TextStyle.Body, 600, numeric: true);
            value.VerticalAlignment = VerticalAlignment.Center;
            item.Children.Add(value);
            var pct = Ui.Text(total > 0 ? $"{share.Combined.CostUsd / total * 100:0}%" : "", TextStyle.Small, 400, OnyxTheme.TextFaintBrush, numeric: true);
            pct.VerticalAlignment = VerticalAlignment.Center;
            item.Children.Add(pct);
            Ui.SetTip(item, $"{Providers.Get(share.Provider).Label} · {Format.Usd(share.Combined.CostUsd)} · {Format.Tokens(share.Combined.TotalTokens)} tokens");
            row.Children.Add(item);
        }
        return row;
    }

    /// <summary>
    /// Daily spend by agent: the project chart's stacked areas, one band per
    /// agent in its own accent, largest at the bottom. Range 30 / 90 / all, as
    /// Daily spend by project.
    /// </summary>
    public static Border AgentPanel(IReadOnlyList<AgentShare> shares, List<DailyEntry> daily, string today, DayRange initial)
    {
        var body = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = AgentChart(shares, daily, initial, today) };
        var picker = RangePicker.Create("Days shown in Daily spend by agent", range => body.Content = AgentChart(shares, daily, range, today), initial, RangePicker.ProjectRanges);
        var panel = Ui.Panel("Daily spend by agent",
            "Not alike: Claude Code's figure is an estimate at per-token rates, Codex's and Antigravity's what the same tokens would cost through each model's API.",
            picker, body);
        Ui.Rise(panel, 80);
        return panel;
    }

    private static UIElement AgentChart(IReadOnlyList<AgentShare> shares, List<DailyEntry> daily, DayRange range, string today)
    {
        var days = DayRanges.DaysIn(daily, range, today).Where(d => Dates.IsDayKey(d.Date)).ToList();
        var bands = shares
            .Select(a => (a.Provider, Values: days.Select(d => Math.Max(0, a.DailyCost.GetValueOrDefault(d.Date))).ToArray()))
            .Where(x => x.Values.Sum() > 0)
            .OrderByDescending(x => x.Values.Sum())
            .ToList();
        var series = bands.Select(x => new ProjectSeries(x.Provider.ToString(), Providers.Get(x.Provider).Label, AgentTheme.AgentHex(Providers.Get(x.Provider)), x.Values, 1)).ToList();
        if (series.Count == 0) return NoDaysInRange(daily, range);

        var stack = new StackPanel();
        stack.Children.Add(ProjectStack.Chart([.. days.Select(d => d.Date)], series));
        var legend = new CenteredWrapPanel { HorizontalSpacing = 10, VerticalSpacing = 8 };
        foreach (var (s, (provider, _)) in series.Zip(bands))
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            content.Children.Add(Ui.Swatch(OnyxTheme.Parse(s.Color) ?? OnyxTheme.SeriesOtherColor));
            content.Children.Add(AgentMark.Create(provider, 18));
            var name = Ui.Text(s.Name, TextStyle.Small, 560, selectable: false);
            name.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(name);
            legend.Children.Add(Ui.PillShape(new Border
            {
                Child = content,
                Padding = new Thickness(9, 5, 11, 5),
                BorderThickness = new Thickness(1),
                BorderBrush = OnyxTheme.BorderBrush,
                Background = OnyxTheme.SurfaceBrush,
            }));
        }
        stack.Children.Add(new Border
        {
            Child = legend,
            Margin = new Thickness(0, 18, 0, 0),
            Padding = new Thickness(0, 16, 0, 0),
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
        });
        return stack;
    }

    /* --------------------------------------------------------- Token table */

    /// <summary>
    /// Per-model token detail. Columns follow the agent: cache writes where
    /// they exist and are priced, reasoning where it is reported. A column of
    /// permanent zeroes reads as "we measured nothing", not "this is not a thing here".
    /// </summary>
    public static ScrollViewer ModelBreakdownTable(ProviderMeta meta, IReadOnlyDictionary<string, UsageCell> perModel, UsageCell combined)
    {
        var columns = new List<Column>
        {
            new("Model"),
            new(meta.MessageNoun == "requests" ? "Requests" : "Messages"),
            new("Input"),
            new("Output"),
        };
        if (meta.HasReasoningTokens) columns.Add(new Column("Reasoning", ("About reasoning tokens", ReasoningTip)));
        if (meta.HasCacheWrites) columns.Add(new Column("Cache write"));
        columns.Add(new Column(meta.CacheReadLabel));
        columns.Add(new Column("Total tokens"));
        columns.Add(new Column("Runtime", Runtime));
        columns.Add(new Column("Cost"));
        var table = new DataTable(columns);

        List<UIElement?> Cells(UIElement first, UsageCell cell, bool unpricedDash)
        {
            var cells = new List<UIElement?>
            {
                first,
                DataTable.Cell(Format.Count(cell.Messages)),
                DataTable.Cell(Format.Tokens(cell.Input)),
                DataTable.Cell(Format.Tokens(cell.Output)),
            };
            // Null is "not reported" (Claude Code's models under All agents), never a measured 0.
            if (meta.HasReasoningTokens) cells.Add(DataTable.Cell(cell.Reasoning is { } reasoning ? Format.Tokens(reasoning) : "—"));
            if (meta.HasCacheWrites) cells.Add(DataTable.Cell(Format.Tokens(cell.CacheWrite5m + cell.CacheWrite1h)));
            cells.Add(DataTable.Cell(Format.Tokens(cell.CacheRead)));
            cells.Add(DataTable.Cell(Format.Tokens(cell.TotalTokens)));
            cells.Add(DataTable.Cell(Format.Duration(cell.RuntimeSeconds)));
            cells.Add(DataTable.Cost(unpricedDash && cell.Unpriced ? "—" : Format.Usd(cell.CostUsd)));
            return cells;
        }

        foreach (var (model, cell) in perModel.OrderByDescending(kv => kv.Value.CostUsd))
        {
            table.AddRow(Cells(DataTable.ModelCell(model, cell.Unpriced), cell, true));
        }
        table.AddFooter(Cells(DataTable.Cell("All models", numeric: false), combined, false));
        return table.Build();
    }

    /* -------------------------------------------------------- Model legend */

    /// <summary>
    /// The legend under a stacked chart. Every figure beside a share is in the
    /// share's own denominator: token counts under the tokens chart, dollars
    /// under the spend chart. A cost beside a token share reads as a cost share.
    /// Summed over the days SHOWN, never all time. Rows run largest share
    /// first, unlike the bars, which stack by price because their shade
    /// encodes it.
    /// </summary>
    public static StackPanel ModelLegend(IReadOnlyList<string> models, UsageBucket window, bool spend)
    {
        var legend = new StackPanel { Margin = new Thickness(0, 20, 0, 0), BorderBrush = OnyxTheme.BorderBrush, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 0) };
        // Unpriced models show no share on the spend chart, so they go last.
        var rows = models
            .Where(m => window.PerModel.TryGetValue(m, out var c) && (spend ? c.CostUsd > 0 || c.TotalTokens > 0 : c.TotalTokens > 0))
            .OrderByDescending(m => spend ? (window.PerModel[m].Unpriced ? -1 : window.PerModel[m].CostUsd) : window.PerModel[m].TotalTokens)
            .ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var model = rows[i];
            var cell = window.PerModel[model];
            var row = new Grid
            {
                ColumnSpacing = 18,
                Padding = new Thickness(4, 10, 4, 10),
                BorderBrush = OnyxTheme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, i == rows.Count - 1 ? 0 : 1),
                Background = OnyxTheme.TransparentBrush,
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 130 });
            if (!spend) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            row.PointerEntered += (_, _) => row.Background = OnyxTheme.SurfaceHoverBrush;
            row.PointerExited += (_, _) => row.Background = OnyxTheme.TransparentBrush;

            var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            name.Children.Add(Ui.Swatch(AgentTheme.ModelColor(model)));
            name.Children.Add(Ui.Text(Format.Model(model), TextStyle.Body, 570));
            row.Children.Add(name);

            var column = 1;
            if (!spend)
            {
                var detail = Ui.Text($"{Format.Tokens(cell.Input)} in · {Format.Tokens(cell.Output)} out · {Format.Tokens(cell.CacheRead)} cached", TextStyle.Small, 400, OnyxTheme.TextFaintBrush, numeric: true);
                detail.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(detail, column++);
                row.Children.Add(detail);
            }
            var denominator = spend ? window.Combined.CostUsd : window.Combined.TotalTokens;
            var share = denominator > 0 ? (spend ? cell.CostUsd : cell.TotalTokens) / denominator * 100 : 0;
            var figure = Ui.Text(spend ? (cell.Unpriced ? "—" : Format.Usd(cell.CostUsd)) : Format.Tokens(cell.TotalTokens), TextStyle.Small, 600, OnyxTheme.AccentBrush, numeric: true);
            figure.HorizontalAlignment = HorizontalAlignment.Right;
            figure.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(figure, column++);
            row.Children.Add(figure);
            var pct = Ui.Text(spend && cell.Unpriced ? "—" : $"{share:0.0}%", TextStyle.Body, 620, OnyxTheme.TextBrush, numeric: true);
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            pct.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(pct, column);
            row.Children.Add(pct);
            legend.Children.Add(row);
        }
        return legend;
    }

    /// <summary>The line under the two stacked model charts: what their order and shades mean.</summary>
    public const string StackedNote = "Most expensive model at the bottom.";

    /// <summary>
    /// How far above the mean of the days shown a day's spend must be to be
    /// marked above trend (Onyx: components, "Points above trend"). Measured
    /// on the owner's history (2026-12-05): spend comes in bursts, so 2.5
    /// marked about one day in seven; 3.5 marks one in 13 to 22 across the
    /// three agents, the nearest to Onyx's one in twenty-five without hiding
    /// every burst.
    /// </summary>
    public const double SpendTrendFactor = 3.5;

    /// <summary>The smallest share of the priced spend that Cost by model draws (0.1%).</summary>
    public const double CostChartMinShare = 0.001;

    /// <summary>
    /// Daily combined spend: Onyx's trend line over every day from the first
    /// to the last, idle days at zero, the days well above trend dotted and
    /// counted in the subtitle. Shared by the overview and a project page.
    /// </summary>
    public static Border SpendPanel(IReadOnlyList<DailyEntry> dated, IReadOnlyList<DailyEntry> daily, UIElement? right)
    {
        if (dated.Count == 0) return Ui.Panel("Daily combined spend", null, right, NoDaysInRange(daily, DayRange.All));
        var byDate = dated.ToDictionary(d => d.Date);
        var keys = dated.Select(d => d.Date).Order(StringComparer.Ordinal).ToList();
        var days = new List<DayPoint>();
        for (var day = Dates.ToDate(keys[0]); day <= Dates.ToDate(keys[^1]); day = day.AddDays(1))
        {
            var key = Dates.ToKey(day);
            days.Add(new DayPoint(key, byDate.TryGetValue(key, out var e) ? e.Combined.CostUsd : 0));
        }
        var threshold = Charts.AboveTrendThreshold(days, SpendTrendFactor);
        var above = days.Count(d => Charts.IsAboveTrend(d.Value, threshold));
        var chart = new TrendChart(days, v => Format.Usd(v), Format.DateLong, Format.UsdTick, Format.DateShort, SpendTrendFactor,
            details: d => byDate.TryGetValue(d.Date, out var e)
                ? new TooltipDetail([new TooltipRow("Tokens", Format.Tokens(e.Combined.TotalTokens)), new TooltipRow("Runtime", Format.Duration(e.Combined.RuntimeSeconds))])
                : null);
        return Ui.Panel("Daily combined spend", above == 0 ? null : $"{above} {(above == 1 ? "day" : "days")} well above trend", right, chart);
    }

    /// <summary>
    /// Cost by model: Onyx's ranking, each model in its own shade, dearest
    /// first. An unpriced model has no cost to rank; the Model prices table
    /// and the notice above flag it. A model under <see cref="CostChartMinShare"/>
    /// of the priced spend is left out (owner's request, 2026-12-15): its bar is
    /// a hairline, and the Token detail table below still lists it.
    /// </summary>
    public static UIElement CostChart(IReadOnlyDictionary<string, UsageCell> perModel)
    {
        var priced = perModel.Where(kv => !kv.Value.Unpriced && kv.Value.CostUsd > 0).ToList();
        var total = priced.Sum(kv => kv.Value.CostUsd);
        var bars = priced.Where(kv => kv.Value.CostUsd >= total * CostChartMinShare)
            .Select(kv => new RankBar(kv.Key, Format.Model(kv.Key), kv.Value.CostUsd, AgentTheme.ModelHex(kv.Key)))
            .ToList();
        if (bars.Count == 0) return Ui.Text("No model usage found.", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
        // Wide enough for the longest name ("auto-review (5.3 Codex)"), capped so the bars keep most of the card.
        var labelWidth = Math.Clamp(bars.Max(b => ChartKit.MeasureText(b.Name)) + 16, 140, 280);
        return new RankChart(bars, v => Format.Usd(v), Format.UsdTick, labelWidth, whole: "the priced spend");
    }

    /// <summary>What a daily chart says when its window holds nothing.</summary>
    public static TextBlock NoDaysInRange(IReadOnlyList<DailyEntry> daily, DayRange range)
    {
        string text;
        if (range == DayRange.All) text = "No dated activity found.";
        else
        {
            var days = range switch { DayRange.Last30 => 30, DayRange.Last60 => 60, _ => 90 };
            var last = DayRanges.LastActiveDate(daily);
            text = $"No activity in the last {days} days." + (last is not null ? $" The most recent was on {Format.DateStamp(last)}." : "");
        }
        var block = Ui.Text(text, TextStyle.Small, 400, OnyxTheme.TextFaintBrush, wrap: true);
        block.HorizontalAlignment = HorizontalAlignment.Center;
        block.Margin = new Thickness(0, 40, 0, 40);
        return block;
    }

    /// <summary>A stacked chart plus its legend, for one window of days.</summary>
    public static UIElement StackedWithLegend(IReadOnlyList<DailyEntry> daily, DayRange range, string today, bool spend, bool animate)
    {
        var days = DayRanges.DaysIn(daily, range, today);
        var models = days.SelectMany(d => d.PerModel.Keys).Distinct().OrderBy(m => m, ModelColors.PriceDescending).ToList();
        if (models.Count == 0) return NoDaysInRange(daily, range);
        var chart = spend
            ? new StackedBarChart(days, models, c => c.CostUsd, Format.UsdTick, v => Format.Usd(v), animate: animate)
            : new StackedBarChart(days, models, c => c.TotalTokens, Format.Tokens, Format.Tokens, animate: animate);
        var stack = new StackPanel();
        stack.Children.Add(chart);
        stack.Children.Add(ModelLegend(models, DayRanges.Sum(days), spend));
        return stack;
    }

    /// <summary>
    /// Onyx's weekday and time-of-day charts of runtime, half width side by
    /// side after the heat map: which days and which hours carry the work.
    /// Runtime, not spend, because the question is where the time goes (owner,
    /// 2026-12-05). The week starts as the heat map's (weekStartsOn). Each has
    /// its own range menu: 30 days on the overview, every day on a project page.
    /// </summary>
    /// <param name="earliest">The first day the history covers: a day before it is not recorded, not idle.</param>
    public static Grid RhythmPanels(IReadOnlyList<DailyEntry> daily, string today, string? earliest, WeekStart weekStart, DayRange initial)
    {
        var first = (int)HeatmapFigure.FirstDay(weekStart);
        static string Hours(double h) => Format.Duration(h * 3600);
        static string Tick(double h) => h <= 0 ? "0" : Format.Duration(h * 3600);

        Border Panel(string title, Func<DayRange, UIElement> chart)
        {
            var body = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = chart(initial) };
            var picker = RangePicker.Create($"Days shown in {title}", range => body.Content = chart(range), initial, RangePicker.ProjectRanges);
            return Ui.Panel(title, "Average runtime per day", picker, body);
        }

        // The column gap is the gap between stacked panels, so the pair sits in the page's rhythm.
        var row = new Grid { ColumnSpacing = 22 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Panel("By day of week", range => WeekdayChart.Create(DayRanges.RuntimeHours(daily, range, today, earliest), Hours, Tick, first)));
        var byTime = Panel("By time of day", range => TimeOfDayChart.Create(DayRanges.RuntimeHourDays(daily, range, today, earliest), Hours, Tick));
        Grid.SetColumn(byTime, 1);
        row.Children.Add(byTime);
        return row;
    }

    /// <summary>The by-model chart's title for each measure.</summary>
    public static string ModelTitle(bool tokens) => tokens ? "Daily tokens by model" : "Daily spend by model";

    /// <summary>
    /// Daily spend or tokens by model: one card with a Cost | Tokens switch
    /// (rulebook: components; two cards until 0.20.0), right after the heat
    /// map. Cost is the default and the choice is not remembered. The range
    /// carries over a switch; the switch redraws this card alone.
    /// </summary>
    /// <param name="initial">The range it opens on: 30 days on the overview, every day on a project page.</param>
    public static Border ModelPanel(IReadOnlyList<DailyEntry> daily, string today, DayRange initial = DayRange.Last30)
    {
        var tokens = false;
        var range = initial;
        return Redrawable(redraw =>
        {
            var title = ModelTitle(tokens);
            var body = new ContentControl
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = StackedWithLegend(daily, range, today, spend: !tokens, animate: true),
            };
            var picker = RangePicker.Create($"Days shown in {title}", r =>
            {
                range = r;
                body.Content = StackedWithLegend(daily, r, today, spend: !tokens, animate: true);
            }, range);
            return Ui.Panel(title, StackedNote, Aside(MeasureSwitch(tokens, t =>
            {
                tokens = t;
                redraw();
            }, "daily use by model"), picker), body);
        });
    }

    /* ------------------------------------------------------------ Switches */

    /// <summary>
    /// A joined switch, as Screen Time draws it: one pill outline holding the
    /// options, a 1px rule between them; the active one the accent, semibold,
    /// with no fill, the others dim text that brightens on hover.
    /// </summary>
    public static Border Switch(IReadOnlyList<(string Key, string Label, string Glyph, string Name)> options, string current, Action<string> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < options.Count; i++)
        {
            var (key, label, glyph, name) = options[i];
            if (i > 0)
                row.Children.Add(new Border { Width = 1, Height = 18, Background = OnyxTheme.BorderBrush, VerticalAlignment = VerticalAlignment.Center });
            var active = current == key;
            var ink = active ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
            var icon = new FontIcon { Glyph = glyph, FontSize = 13, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
            var text = Ui.Text(label, TextStyle.Small, active ? 600 : 500, ink, selectable: false);
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            content.Children.Add(icon);
            content.Children.Add(text);
            var option = new Button
            {
                Content = content,
                Padding = new Thickness(12, 4, 12, 4),
                MinWidth = 0,
                MinHeight = 0,
                Background = OnyxTheme.TransparentBrush,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            option.SizeChanged += (_, e) => option.CornerRadius = new CornerRadius(e.NewSize.Height / 2);
            foreach (var state in new[] { "PointerOver", "Pressed" })
            {
                option.Resources[$"ButtonBackground{state}"] = OnyxTheme.TransparentBrush;
                option.Resources[$"ButtonBorderBrush{state}"] = OnyxTheme.TransparentBrush;
            }
            if (!active)
            {
                option.PointerEntered += (_, _) => icon.Foreground = text.Foreground = OnyxTheme.TextBrush;
                option.PointerExited += (_, _) => icon.Foreground = text.Foreground = OnyxTheme.TextDimBrush;
            }
            AutomationProperties.SetName(option, name);
            option.Click += (_, _) =>
            {
                if (key != current) changed(key);
            };
            row.Children.Add(option);
        }
        return Ui.PillShape(new Border
        {
            Child = row,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
        });
    }

    /// <summary>Cost | Tokens, for a chart that can count either.</summary>
    public static Border MeasureSwitch(bool tokens, Action<bool> changed, string chart) =>
        Switch([("cost", "Cost", "", $"Show {chart} as cost"), ("tokens", "Tokens", "", $"Show {chart} as tokens")],
            tokens ? "tokens" : "cost", k => changed(k == "tokens"));

    /// <summary>
    /// A card that redraws on its own: a switch inside it calls the action it
    /// is given, and only this card is rebuilt, not the page. The control that
    /// had the keyboard gets it back (matched by its automation name).
    /// </summary>
    public static Border Redrawable(Func<Action, UIElement> build)
    {
        var host = new Border();
        void Redraw()
        {
            var focused = host.XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
            var name = focused is not null && Within(focused, host) ? AutomationProperties.GetName(focused) : null;
            // Back the same way it came, so a click leaves no keyboard focus ring.
            var how = focused is Control { FocusState: not FocusState.Unfocused } had ? had.FocusState : FocusState.Programmatic;
            var card = build(Redraw);
            host.Child = card;
            if (string.IsNullOrEmpty(name) || card is not FrameworkElement fe) return;
            fe.Loaded += (_, _) =>
            {
                if (Find(fe, name) is Control c) c.Focus(how);
            };
        }
        host.Child = build(Redraw);
        return host;
    }

    private static bool Within(DependencyObject d, DependencyObject ancestor)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
            if (x == ancestor) return true;
        return false;
    }

    private static DependencyObject? Find(DependencyObject root, string name)
    {
        if (AutomationProperties.GetName(root) == name) return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), name) is { } hit) return hit;
        return null;
    }

    /// <summary>Controls side by side in a card's head, in the order given.</summary>
    public static StackPanel Aside(params UIElement?[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Top };
        foreach (var item in items)
            if (item is FrameworkElement e)
            {
                e.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(e);
            }
        return row;
    }

    /* ------------------------------------------------------------ Notices */

    /// <summary>A notice box, in the warning style.</summary>
    public static Border Notice(UIElement content)
    {
        var row = new Grid { ColumnSpacing = 13 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = new FontIcon { Glyph = "", FontSize = 16, Foreground = OnyxTheme.DangerBrush, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) };
        row.Children.Add(icon);
        Grid.SetColumn((FrameworkElement)content, 1);
        row.Children.Add(content);
        return new Border
        {
            Padding = new Thickness(19, 15, 19, 15),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            BorderThickness = new Thickness(1),
            BorderBrush = OnyxTheme.DangerBrush,
            Background = OnyxTheme.DangerDimBrush,
            Margin = new Thickness(0, 0, 0, 22),
            Child = row,
        };
    }

    /// <summary>Only when a model string has no rate-card entry: tokens counted, cost excluded.</summary>
    public static UIElement? UnpricedNotice(ProviderMeta meta, IReadOnlyList<string> models)
    {
        if (models.Count == 0) return null;
        var one = models.Count == 1;
        var text = Ui.Paragraph(
            $"Unpriced model{(one ? "" : "s")}: {string.Join(" ", models.Select(m => $"`{m}`"))}. Tokens are counted but excluded from cost. Set {(one ? "its" : "their")} price in Model prices at the bottom of {(meta.IsCombined ? "its agent's" : "the")} overview.", OnyxTheme.TextDimBrush);
        return Notice(text);
    }

    /// <summary>
    /// The parse's warnings, verbatim. Not "N files could not be read": the same
    /// list carries a merge-rule cycle and an archive that could not be written.
    /// </summary>
    public static UIElement? ParseWarnings(IReadOnlyList<string> warnings)
    {
        if (warnings.Count == 0) return null;
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(Ui.Paragraph(
            (warnings.Count == 1 ? "The parse reported a problem" : $"The parse reported {warnings.Count} problems")
            + " and carried on. Anything it could not read is missing from the totals below.", OnyxTheme.TextDimBrush));
        foreach (var warning in warnings.Take(4)) stack.Children.Add(Ui.Paragraph("• " + warning, OnyxTheme.TextDimBrush));
        return Notice(stack);
    }

    /* ------------------------------------------------------- Empty states */

    /// <summary>
    /// The parse worked and found nothing: say which agent, where it looked, /// and how to point it elsewhere - not a page of $0.00.
    /// </summary>
    public static Border EmptyState(ProviderMeta meta, IReadOnlyList<string> warnings)
    {
        var stack = new StackPanel();
        var title = Ui.Text($"No {meta.Label} usage found yet", TextStyle.H2, 620, spacing: -0.015);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        stack.Children.Add(title);
        var lead = Ui.Paragraph($"Nothing was found to read, so there is nothing to show. That is the expected state before you have used {meta.Label} — or if its transcripts live somewhere this app did not look.");
        lead.Margin = new Thickness(0, 5, 0, 20);
        lead.MaxWidth = 620;
        lead.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(lead);

        var facts = new Grid { ColumnSpacing = 18, RowSpacing = 8 };
        facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        (string, string)[] rows =
        [
            ("Looked in", $"`{meta.TranscriptHint}`"),
            ("Somewhere else?", $"Set `{meta.TranscriptEnvVar}` and restart the app."),
            ("Already used it?", "Hit Refresh — transcripts are read when you ask, and when they change."),
        ];
        for (var i = 0; i < rows.Length; i++)
        {
            facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var dt = Ui.Text(rows[i].Item1, TextStyle.Small, 600, OnyxTheme.TextFaintBrush);
            Grid.SetRow(dt, i);
            facts.Children.Add(dt);
            var dd = Ui.Paragraph(rows[i].Item2, OnyxTheme.TextDimBrush);
            Grid.SetRow(dd, i);
            Grid.SetColumn(dd, 1);
            facts.Children.Add(dd);
        }
        stack.Children.Add(facts);

        if (warnings.Count > 0)
        {
            var expander = new Expander
            {
                Header = Ui.Text($"What the parser reported ({warnings.Count})", TextStyle.Small, 400, OnyxTheme.TextFaintBrush),
                Margin = new Thickness(0, 22, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            var list = new StackPanel { Spacing = 4 };
            foreach (var w in warnings.Take(5)) list.Children.Add(Ui.Paragraph("• " + w, OnyxTheme.TextDimBrush));
            expander.Content = list;
            stack.Children.Add(expander);
        }
        var card = Ui.Card(stack, new Thickness(30, 30, 30, 26));
        card.Margin = new Thickness(0, 0, 0, 22);
        return card;
    }
}

/// <summary>Where the rate cards and project files live, for the copy that names them.</summary>
public static class Config
{
    public static string RateCardHint(ProviderMeta meta) =>
        Path.Combine(AppPaths.ConfigDir, UsageCore.Config.AppConfig.PricingFileName(meta.Id));

    public static string ProjectsHint(ProviderMeta meta) =>
        Path.Combine(AppPaths.ConfigDir, UsageCore.Config.AppConfig.ProjectsFileName(meta.Id));
}
