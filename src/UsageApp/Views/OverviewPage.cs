using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using UsageApp.Charting;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;

namespace UsageApp.Views;

/// <summary>
/// One agent's overview: the headline, daily spend, cost by model, the twelve
/// activity cards and the heat map, the stacked daily charts, then the token
/// and price tables. A project page is the same page at project scope.
/// </summary>
/// <param name="toPrices">Opened from a project's unpriced notice: scroll to Model prices once.</param>
public sealed class OverviewPage(PageContext ctx, bool toPrices = false) : IPage
{
    private bool _toPrices = toPrices;

    public UIElement Build()
    {
        var meta = ctx.State.Meta;
        var data = ctx.State.Current;
        var page = new StackPanel { Padding = new Thickness(0, 34, 0, 0) };

        if (data.Report is null && data.Error is not null && !data.Loading) return ErrorView(meta, data.Error);
        // Before the first read: the page itself, built from stand-in data and turned into shapes.
        var report = Placeholder.Real(data.Report) ?? Placeholder.Report(meta.Id);
        if (ReportState.IsEmpty(report))
        {
            page.Children.Add(Parts.EmptyState(meta, report.Diagnostics.Warnings));
            return page;
        }

        var global = report.Global;
        var daily = report.Daily;
        var modelCount = global.PerModel.Count;
        var activeDays = daily.Count(d => d.Combined.CostUsd > 0);
        var avgPerDay = activeDays > 0 ? global.Combined.CostUsd / activeDays : 0;

        // ---- Headline: the number to check first ------------------------------
        var extras = new List<UIElement>
        {
            Parts.HeadlineMeta($"across {Format.Count(report.Projects.Count)} {(report.Projects.Count == 1 ? "project" : "projects")} · {Format.Count(modelCount)} {(modelCount == 1 ? "model" : "models")} · {Format.Count(activeDays)} active {(activeDays == 1 ? "day" : "days")}"),
        };
        // Say what span these totals cover: agents delete their own transcripts,
        // so "total" is a window, and a shrinking one must not read as less spend.
        if (report.Coverage is { EarliestDate: { } from, LatestDate: { } to } coverage)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 10, 0, 0) };
            line.Children.Add(Ui.Text($"{Format.DateShort(from)} – {Format.DateShort(to)}", TextStyle.Small, 400, OnyxTheme.TextFaintBrush));
            if (coverage.Restored)
            {
                var badge = Ui.Pill($"{Format.Count(coverage.ArchivedOnlyDays)} archived", OnyxTheme.TextDimBrush, OnyxTheme.BorderStrongBrush);
                Ui.SetTip(badge, $"{coverage.ArchivedOnlyDays} earlier {(coverage.ArchivedOnlyDays == 1 ? "day is" : "days are")} kept from this app's own archive. {(meta.IsCombined ? "Every agent has" : $"{meta.Label} has")} already deleted those transcripts, so the numbers come from what was recorded before they went.");
                line.Children.Add(badge);
            }
            extras.Add(line);
        }
        var headline = Ui.Card(
            Parts.HeadlineGrid(meta, global.Combined.CostUsd, extras,
                (Format.Tokens(global.Combined.TotalTokens), $"{Format.Count(global.Combined.Messages)} {meta.MessageNoun}"),
                (Format.Duration(global.Combined.RuntimeSeconds), $"{Format.Usd(avgPerDay)} avg / active day"),
                global.Combined, report.Agents is { } agents ? Parts.AgentSplit(agents) : null),
            new Thickness(44, 40, 44, 40));
        headline.Margin = new Thickness(0, 0, 0, 22);
        Ui.Rise(headline);
        page.Children.Add(headline);

        // Assigned below; the link reads it when clicked.
        FrameworkElement? pricesPanel = null;
        if (Parts.UnpricedNotice(meta, report.Diagnostics.UnpricedModels, meta.IsCombined ? null : () => { if (pricesPanel is not null) ctx.ScrollTo(pricesPanel); }) is { } unpriced) page.Children.Add(unpriced);
        if (Parts.ParseWarnings(ReportState.NoteworthyWarnings(report.Diagnostics.Warnings)) is { } warnings) page.Children.Add(warnings);

        // ---- Daily combined spend ---------------------------------------------
        UIElement? Largest(bool tokens)
        {
            if (report.Projects.MaxBy(p => tokens ? p.Combined.TotalTokens : p.Combined.CostUsd) is not { } top) return null;
            var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var caption = Ui.Text("Largest project", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush);
            caption.HorizontalAlignment = HorizontalAlignment.Right;
            box.Children.Add(caption);
            var line = new TextBlock { FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Body), FontWeight = OnyxFonts.Weight(600), Foreground = OnyxTheme.TextBrush, HorizontalAlignment = HorizontalAlignment.Right };
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = top.Name + " " });
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = tokens ? Format.Tokens(top.Combined.TotalTokens) : Format.Usd(top.Combined.CostUsd), Foreground = OnyxTheme.AccentBrush });
            box.Children.Add(line);
            // It names a project, so it opens it (rulebook: ui, "Everything that names a thing links to it").
            Ui.Clickable(box, $"Largest project: open {top.Name}", () => ctx.Navigate(new Route(PageKind.Project, top.Id)));
            box.PointerEntered += (_, _) => line.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
            box.PointerExited += (_, _) => line.TextDecorations = Windows.UI.Text.TextDecorations.None;
            return box;
        }
        var spend = Parts.SpendPanel(ctx, [.. daily.Where(d => Dates.IsDayKey(d.Date))], daily, Largest);
        Ui.Rise(spend, 100);
        page.Children.Add(spend);
        if (report.Agents is { } shares) page.Children.Add(Parts.AgentPanel(ctx, shares, daily, DayRanges.Today(report), DayRange.Last30));

        // ---- Cost by model -------------------------------------------------------
        page.Children.Add(CostPanel(ctx, report, global.PerModel));

        // ---- Activity: the cards, the heat map, then the daily charts ----------
        page.Children.Add(Ui.SectionTitle("Activity"));
        page.Children.Add(ScoreCards.Build(meta, report.Activity, global.Combined, openProject: id => ctx.Navigate(new Route(PageKind.Project, id))));
        page.Children.Add(ActivityCard(ctx, report, daily, projectId: null));

        // By model right after the heat map (owner, 2026-12-16).
        var today = DayRanges.Today(report);
        page.Children.Add(Parts.ModelPanel(ctx, daily, today));
        page.Children.Add(Parts.RhythmPanels(daily, today, report.Coverage?.EarliestDate, report.Settings.WeekStartsOn, DayRange.Last30));
        page.Children.Add(ProjectPanel(report, today));

        // ---- The detail tables: tokens, then the rates behind the costs --------
        page.Children.Add(TokenPanel(meta, global.PerModel, global.Combined));
        // Prices are set per agent, each against its own rate card; All agents has none of its own.
        if (!meta.IsCombined)
        {
            var prices = Ui.Panel("Model prices", ModelPrices.Subtitle, null, ModelPrices.Table(ctx, global.PerModel, report.ModelRates));
            pricesPanel = prices;
            page.Children.Add(prices);
            if (_toPrices && Placeholder.Real(data.Report) is not null)
            {
                _toPrices = false;
                prices.Loaded += (_, _) => ctx.ScrollTo(prices);
            }
        }
        return Placeholder.Real(data.Report) is null ? Skeleton.Apply(page) : page;
    }

    /// <summary>How many projects get a band of their own; the rest, and every hidden one, are Other.</summary>
    private const int MaxProjectBands = 8;

    /// <summary>
    /// Daily spend or tokens by project: stacked areas, each project in its own colour,
    /// over the last 30 days (the default), the last 90 or every day. Which
    /// projects get a band is decided over the days shown.
    /// </summary>
    private Border ProjectPanel(UsageReport report, string today)
    {
        var range = DayRange.Last30;
        var panel = Parts.ByMeasure(ctx, tokens =>
        {
            var title = tokens ? "Daily tokens by project" : "Daily spend by project";
            var body = new ContentControl
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = ProjectChart(report, range, today, tokens),
            };
            var picker = RangePicker.Create($"Days shown in {title}", r =>
            {
                range = r;
                body.Content = ProjectChart(report, r, today, tokens);
            }, range, RangePicker.ProjectRanges);
            return Ui.Panel(title, null, picker, body);
        });
        Ui.Rise(panel, 65);
        return panel;
    }

    private UIElement ProjectChart(UsageReport report, DayRange range, string today, bool tokens)
    {
        var days = DayRanges.DaysIn(report.Daily, range, today);
        var index = days.Select((d, i) => (d.Date, i)).ToDictionary(x => x.Date, x => x.i, StringComparer.Ordinal);
        var hidden = ctx.State.Hidden.For(ctx.State.Provider);
        var colors = ctx.Colors.For(ctx.State.Provider, report.Projects);

        var perProject = report.Projects.Select(p =>
        {
            var values = new double[days.Count];
            foreach (var day in p.Daily)
            {
                if (index.TryGetValue(day.Date, out var i)) values[i] = Math.Max(0, tokens ? day.Combined.TotalTokens : day.Combined.CostUsd);
            }
            return (Project: p, Values: values, Total: values.Sum());
        }).Where(x => x.Total > 0).ToList();
        var ranked = perProject.Where(x => !hidden.Contains(x.Project.Id)).OrderByDescending(x => x.Total).ToList();
        var hiddenOnes = perProject.Where(x => hidden.Contains(x.Project.Id)).ToList();
        // As the donut does: at exactly one over the cap, Other would stand for one project.
        var collapse = hiddenOnes.Count > 0 || ranked.Count > MaxProjectBands + 1;
        var banded = collapse ? ranked.Take(MaxProjectBands).ToList() : ranked;
        var rest = collapse ? ranked.Skip(MaxProjectBands).Concat(hiddenOnes).ToList() : [];

        var series = banded.Select(x => new ProjectSeries(x.Project.Id, x.Project.Name, colors[x.Project.Id].Hex, x.Values, 1)).ToList();
        if (rest.Count > 0)
        {
            var sums = new double[days.Count];
            foreach (var x in rest) for (var i = 0; i < sums.Length; i++) sums[i] += x.Values[i];
            series.Add(new ProjectSeries(null, hiddenOnes.Count == rest.Count ? "Hidden" : "Others", null, sums, rest.Count));
        }
        if (series.Count == 0) return Parts.NoDaysInRange(report.Daily, range);

        var stack = new StackPanel();
        stack.Children.Add(ProjectStack.Chart([.. days.Select(d => d.Date)], series, tokens));
        stack.Children.Add(ProjectLegend(series));
        return stack;
    }

    /// <summary>
    /// Chips in stack order: the colour, the logo where there is one, the name -
    /// nothing else, by the owner's choice; the figures are in the tooltip.
    /// Centred, each wrapped line too. A project's chip opens it.
    /// </summary>
    private UIElement ProjectLegend(List<ProjectSeries> series)
    {
        var panel = new CenteredWrapPanel { HorizontalSpacing = 10, VerticalSpacing = 8 };
        foreach (var s in series)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            content.Children.Add(Ui.Swatch(OnyxTheme.Parse(s.Color) ?? OnyxTheme.SeriesOtherColor));
            content.Children.Add(s.Id is not null
                ? ProjectLogoView.Create(s.Name, ctx.Logos.PathFor(ctx.State.Provider, s.Name), 18)
                : Ui.Text($"+{s.Projects}", TextStyle.Caption, 620, OnyxTheme.TextFaintBrush, numeric: true, selectable: false));
            var name = Ui.Text(s.Name, TextStyle.Small, 560, selectable: false);
            name.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(name);
            var chip = Ui.PillShape(new Border
            {
                Child = content,
                Padding = new Thickness(9, 5, 11, 5),
                BorderThickness = new Thickness(1),
                BorderBrush = OnyxTheme.BorderBrush,
                Background = OnyxTheme.SurfaceBrush,
            });
            if (s.Id is { } id)
            {
                Ui.HoverLift(chip, 1);
                chip.PointerEntered += (_, _) => chip.Background = new SolidColorBrush(Ui.HoverOn(OnyxTheme.SurfaceBrush.Color));
                chip.PointerExited += (_, _) => chip.Background = OnyxTheme.SurfaceBrush;
                chip.Tapped += (_, _) => ctx.Navigate(new Route(PageKind.Project, id));
                OnyxCursor.Hand(chip);
                chip.IsTabStop = true;
                chip.UseSystemFocusVisuals = true;
                chip.KeyDown += (_, e) =>
                {
                    if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space) ctx.Navigate(new Route(PageKind.Project, id));
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, $"Open {s.Name}");
            }
            else
            {
                Ui.SetTip(chip, $"{s.Projects} {(s.Projects == 1 ? "project" : "projects")}, combined");
            }
            panel.Children.Add(chip);
        }
        return new Border
        {
            Child = panel,
            Margin = new Thickness(0, 18, 0, 0),
            Padding = new Thickness(0, 16, 0, 0),
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
        };
    }

    /// <summary>
    /// The Cost by model panel, with where the rates came from; by tokens it
    /// is Tokens by model, where no rate applies. Shared with a project page.
    /// </summary>
    internal static Border CostPanel(PageContext ctx, UsageReport report, IReadOnlyDictionary<string, UsageCell> perModel)
    {
        var rateNote = report.PricingLastVerified is { } verified
            ? $"Rates from {(report.PricingSource == "built-in" ? "the built-in rate card" : $"`{report.PricingSource}`")}, last verified {Format.DateStamp(verified)}."
            : null;
        var panel = Parts.ByMeasure(ctx, tokens =>
            Ui.Panel(tokens ? "Tokens by model" : "Cost by model", tokens ? null : rateNote, null, Parts.ModelRanking(perModel, tokens)));
        Ui.Rise(panel, 140);
        return panel;
    }

    /// <summary>The Token detail by model panel. Shared with a project page.</summary>
    internal static Border TokenPanel(UsageCore.ProviderMeta meta, IReadOnlyDictionary<string, UsageCell> perModel, UsageCell combined) =>
        Ui.Panel("Token detail by model",
            meta.HasCacheWrites
                ? "Cache writes are split by TTL internally and priced separately; the column below shows their sum."
                : "Input counts only the uncached remainder of each prompt — the cached part is billed at a tenth of the rate and has its own column.",
            null, Parts.ModelBreakdownTable(meta, perModel, combined));

    /// <summary>
    /// The heat map, by spend or by tokens, with the week-on-week trend and
    /// Expand - to the agent's full history, or with a project id to that
    /// project's.
    /// </summary>
    private static Border ActivityPanel(PageContext ctx, UsageReport report, List<DailyEntry> daily, string? projectId, bool tokens)
    {
        // The last seven recorded days against the seven before them.
        double Of(DailyEntry d) => tokens ? d.Combined.TotalTokens : d.Combined.CostUsd;
        var recent = daily.TakeLast(7).Sum(Of);
        var previous = daily.SkipLast(7).TakeLast(7).Sum(Of);
        UIElement? trend = null;
        if (daily.Count > 7 && previous > 0)
        {
            var pct = (recent - previous) / previous * 100;
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            // More is green and less is red, in both measures: more means more
            // work done (owner, 2026-12-18; it was red for more spend, and
            // neutral for tokens), by the owner's choice over the design system's
            // "red only for money going out".
            var colour = pct > 0 ? OnyxTheme.SuccessBrush : pct < 0 ? OnyxTheme.DangerBrush : OnyxTheme.TextBrush;
            line.Children.Add(Ui.Text($"{(pct > 0 ? "↑" : "↓")} {Math.Abs(pct):0}%", TextStyle.H2, 640, colour, numeric: true));
            var vs = Ui.Text("vs previous 7 days", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
            vs.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(vs);
            trend = line;
        }

        // Always offered, by the owner's choice: it used to appear only once
        // some day was older than the strip, a control that came and went.
        var expand = Ui.Button("Expand", padding: new Thickness(14, 5, 14, 5));
        expand.Click += (_, _) => ctx.Navigate(new Route(PageKind.Activity, projectId));
        return Ui.Panel(ActivityTitle(tokens), null, trend, HeatmapFigure.Recent(report, daily, expand, tokens));
    }

    /// <summary>The spend heat map keeps its old name; the token one says what it counts.</summary>
    internal static string ActivityTitle(bool tokens) => tokens ? "Daily token activity" : "Daily activity";

    /// <summary>The heat map in the measure the top bar's switch shows. Shared with a project page.</summary>
    internal static Border ActivityCard(PageContext ctx, UsageReport report, List<DailyEntry> daily, string? projectId) =>
        Parts.ByMeasure(ctx, tokens => ActivityPanel(ctx, report, daily, projectId, tokens));

    public static UIElement ErrorView(UsageCore.ProviderMeta meta, string error)
    {
        var page = new StackPanel { Padding = new Thickness(0, 34, 0, 0) };
        page.Children.Add(Parts.Notice(Ui.Paragraph(
            $"Could not read your {meta.Label} transcripts. {error}\nExpected them under `{meta.TranscriptHint}`. Set `{meta.TranscriptEnvVar}` if yours live elsewhere, then hit Refresh.", OnyxTheme.TextDimBrush)));
        return page;
    }
}
