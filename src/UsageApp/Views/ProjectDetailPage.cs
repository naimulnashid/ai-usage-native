using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.Charting;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Config;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;
using Column = UsageApp.Controls.Column;

namespace UsageApp.Views;

/// <summary>
/// One project: the overview's sections in the overview's order, at project
/// scope - without the Activity cards' "when" row and the Model prices table -
/// then what only a project has, its day-by-model table.
/// </summary>
public sealed class ProjectDetailPage(PageContext ctx, string projectId) : IPage
{
    public Route Back { get; } = new(PageKind.Projects);

    public UIElement Build()
    {
        var meta = ctx.State.Meta;
        var data = ctx.State.Current;
        var page = new StackPanel { Padding = new Thickness(0, 26, 0, 0) };
        page.Children.Add(Ui.Link("← All projects", () => ctx.Navigate(Back)));

        if (data.Report is null && data.Error is not null && !data.Loading) return OverviewPage.ErrorView(meta, data.Error);
        var report = Placeholder.Real(data.Report) ?? Placeholder.Report(meta.Id, projectId);
        var project = report.Projects.FirstOrDefault(p => p.Id == projectId);
        if (project is null)
        {
            var notice = Parts.Notice(Ui.Paragraph($"Project not found. No project with id `{projectId}` in the current scan.", OnyxTheme.TextDimBrush));
            notice.Margin = new Thickness(0, 16, 0, 22);
            page.Children.Add(notice);
            return page;
        }

        var combined = project.Combined;
        var daily = project.Daily;
        var dated = daily.Where(d => Dates.IsDayKey(d.Date)).ToList();
        var peak = daily.Count == 0 ? null : daily.Aggregate((best, d) => d.Combined.CostUsd > best.Combined.CostUsd ? d : best);
        var activeDays = daily.Count(d => d.Combined.CostUsd > 0);
        var avgPerDay = activeDays > 0 ? combined.CostUsd / activeDays : 0;
        var share = report.Global.Combined.CostUsd > 0 ? combined.CostUsd / report.Global.Combined.CostUsd * 100 : 0;

        // ---- Headline -----------------------------------------------------------
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 26) };
        // A Grid, so a long name is ellipsised before the menu, never under it.
        var nameRow = new Grid { ColumnSpacing = 16 };
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.Children.Add(ProjectLogoView.Create(project.Name, ctx.Logos.PathFor(meta.Id, project.Name), 52));
        var nameLine = new Grid { ColumnSpacing = 12, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Ui.Text(project.Name, TextStyle.H1, 640, spacing: -0.025);
        Ui.SetTip(title, project.Name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        nameLine.Children.Add(title);
        var isHidden = ctx.State.Hidden.For(meta.Id).Contains(project.Id);
        if (isHidden)
        {
            var pill = Ui.Pill("Hidden", OnyxTheme.TextDimBrush, OnyxTheme.BorderStrongBrush);
            pill.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(pill, 1);
            nameLine.Children.Add(pill);
        }
        Grid.SetColumn(nameLine, 1);
        nameRow.Children.Add(nameLine);
        // The card's own menu. Merging takes this project off the report, so
        // the page moves on to the one it was merged into.
        var menu = new ProjectMenu(ctx, ctx.Redraw, target => ctx.Navigate(new Route(PageKind.Project, target)))
            .Create(meta, project, isHidden, ctx.Colors.For(meta.Id, report.Projects)[project.Id], report.Projects, ProjectSettings.Load(meta.Id));
        menu.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(menu, 2);
        nameRow.Children.Add(menu);
        head.Children.Add(nameRow);
        var path = Ui.Text(project.Cwd ?? project.Id, TextStyle.Small, 400, OnyxTheme.TextFaintBrush, wrap: true);
        path.Margin = new Thickness(0, 6, 0, 0);
        head.Children.Add(path);
        if (project.MergedFrom.Count > 0)
        {
            var merged = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            merged.Children.Add(Ui.Paragraph("Includes usage merged from " + string.Join(", ", project.MergedFrom.Select(m => $"`{m}`")), OnyxTheme.TextDimBrush));
            merged.Children.Add(Ui.InfoTip("About merged projects", meta.IsCombined
                ? "All agents matches each agent's projects by folder, and keeps every merge made on an agent's own page. These were merged here, from a project's ⋯ menu, for what the folders did not match."
                : $"{meta.Label} keys projects by working directory, so renaming or moving a folder starts a new project and splits its history. These directories are stitched back together by a merge - set from a project's ⋯ menu, or in {Config.ProjectsHint(meta)}."));
            head.Children.Add(merged);
        }

        var headline = new StackPanel();
        headline.Children.Add(head);
        headline.Children.Add(Parts.HeadlineGrid(meta, combined.CostUsd,
            project.Agents is { } agents
                ? [Parts.HeadlineMeta($"{share:0.0}% of all spend · {Format.Usd(avgPerDay)} avg / active day"), Parts.AgentSplit(agents)]
                : [Parts.HeadlineMeta($"{share:0.0}% of all spend · {Format.Usd(avgPerDay)} avg / active day")],
            (Format.Tokens(combined.TotalTokens), $"{Format.Count(combined.Messages)} {meta.MessageNoun} · {Format.Count(project.Sessions.Count)} sessions"),
            (Format.Duration(combined.RuntimeSeconds), $"across {Format.Count(activeDays)} active days"),
            combined));
        var headlineCard = Ui.Card(headline, new Thickness(44, 40, 44, 40));
        headlineCard.Margin = new Thickness(0, 16, 0, 22);
        Ui.Rise(headlineCard);
        page.Children.Add(headlineCard);

        var unpricedHere = project.PerModel.Where(kv => kv.Value.Unpriced).Select(kv => kv.Key).ToList();
        if (Parts.UnpricedNotice(meta, unpricedHere, meta.IsCombined ? null : () => ctx.Navigate(new Route(PageKind.Overview, Prices: true))) is { } unpriced) page.Children.Add(unpriced);

        // ---- The overview's sections, in the overview's order --------------------
        // Same panels, same names, this project's data - so the two pages read
        // as one page at two scopes. What only a project has comes after.
        UIElement? peakBox = null;
        if (peak is not null)
        {
            var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var caption = Ui.Text("Peak day", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush);
            caption.HorizontalAlignment = HorizontalAlignment.Right;
            box.Children.Add(caption);
            var line = new TextBlock { FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Body), FontWeight = OnyxFonts.Weight(600), Foreground = OnyxTheme.TextBrush, HorizontalAlignment = HorizontalAlignment.Right };
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Format.DateLong(peak.Date) + " " });
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Format.Usd(peak.Combined.CostUsd), Foreground = OnyxTheme.AccentBrush });
            box.Children.Add(line);
            peakBox = box;
        }
        var spend = Parts.SpendPanel(dated, daily, peakBox);
        Ui.Rise(spend, 100);
        page.Children.Add(spend);
        if (project.Agents is { } shares) page.Children.Add(Parts.AgentPanel(shares, daily, DayRanges.Today(report), DayRange.All));

        page.Children.Add(OverviewPage.CostPanel(report, project.PerModel));

        if (project.Activity is { } activity)
        {
            page.Children.Add(Ui.SectionTitle("Activity"));
            page.Children.Add(ScoreCards.Build(meta, activity, combined, showWhen: false));
        }
        page.Children.Add(OverviewPage.ActivityCard(ctx, report, daily, project.Id));

        var today = DayRanges.Today(report);
        page.Children.Add(Parts.ModelPanel(daily, today, DayRange.All));
        page.Children.Add(Parts.RhythmPanels(daily, today, report.Coverage?.EarliestDate, report.Settings.WeekStartsOn, DayRange.All));
        page.Children.Add(OverviewPage.TokenPanel(meta, project.PerModel, combined));

        // ---- This project's own table ------------------------------------------------
        page.Children.Add(Ui.Panel("Daily breakdown by model", null, null, ModelDailyTable(meta, daily)));
        return Placeholder.Real(data.Report) is null ? Skeleton.Apply(page) : page;
    }

    /// <summary>One row per (day, model), newest first; each new day ruled a shade brighter.</summary>
    private static UIElement ModelDailyTable(ProviderMeta meta, List<DailyEntry> daily)
    {
        var rows = daily.OrderByDescending(d => d.Date, Comparer<string>.Create(Dates.CompareKeys))
            .SelectMany(d => d.PerModel.Where(kv => kv.Value.TotalTokens > 0 || kv.Value.RuntimeSeconds > 0)
                .OrderByDescending(kv => kv.Value.CostUsd)
                .Select(kv => (d.Date, Model: kv.Key, Cell: kv.Value)))
            .ToList();
        if (rows.Count == 0) return Ui.Text("No per-model activity to break down.", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);

        var columns = new List<Column>
        {
            new("Date"), new("Model"), new(meta.MessageNoun == "requests" ? "Requests" : "Messages"), new("Input"), new("Output"),
        };
        if (meta.HasCacheWrites) columns.Add(new Column("Cache write"));
        columns.Add(new Column(meta.CacheReadLabel));
        columns.Add(new Column("Runtime", Parts.Runtime));
        columns.Add(new Column("Cost"));
        var table = new DataTable(columns);
        for (var i = 0; i < rows.Count; i++)
        {
            var (date, model, cell) = rows[i];
            var newDay = i == 0 || rows[i - 1].Date != date;
            var cells = new List<UIElement?>
            {
                DataTable.Cell(newDay ? date : "", newDay ? OnyxTheme.TextBrush : OnyxTheme.TextFaintBrush, numeric: false),
                DataTable.ModelCell(model, cell.Unpriced, alignRight: true),
                DataTable.Cell(Format.Count(cell.Messages)),
                DataTable.Cell(Format.Tokens(cell.Input)),
                DataTable.Cell(Format.Tokens(cell.Output)),
            };
            if (meta.HasCacheWrites) cells.Add(DataTable.Cell(Format.Tokens(cell.CacheWrite5m + cell.CacheWrite1h)));
            cells.Add(DataTable.Cell(Format.Tokens(cell.CacheRead)));
            cells.Add(DataTable.Cell(Format.Duration(cell.RuntimeSeconds)));
            cells.Add(DataTable.Cost(cell.Unpriced ? "—" : Format.Usd(cell.CostUsd)));
            table.AddRow(cells, separatorAbove: newDay && i > 0);
        }
        return table.Build();
    }
}
