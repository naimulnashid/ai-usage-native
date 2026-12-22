using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using UsageApp.Charting;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore;
using UsageCore.Config;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace UsageApp.Views;

/// <summary>
/// The projects ranked by spend, under share-of-spend and share-of-tokens
/// donuts that answer the one question a list cannot: is this one project or twelve?
/// </summary>
public sealed class ProjectsPage(PageContext ctx) : IPage
{
    private bool _showAll;

    // Kept for the page's life, so a refresh or a hide keeps what was typed.
    private string _filter = "";
    private ProjectSort _sort = ProjectSort.Spend;
    private TextBox? _search;

    /// <summary>The filter box, for the "/" key.</summary>
    public Control? Search => _search;

    private enum ProjectSort { Spend, Tokens, Runtime, ActiveDays, Name }

    /// <summary>Spend first: the order the page has always had.</summary>
    private static readonly ProjectSort[] SortOptions = [ProjectSort.Spend, ProjectSort.Tokens, ProjectSort.Runtime, ProjectSort.ActiveDays, ProjectSort.Name];

    private static string SortLabel(ProjectSort sort) => sort switch
    {
        ProjectSort.Tokens => "Tokens",
        ProjectSort.Runtime => "Runtime",
        ProjectSort.ActiveDays => "Active days",
        ProjectSort.Name => "Name",
        _ => "Spend",
    };

    /// <summary>Figures largest first, names A to Z (rulebook: components, "Table"); spend breaks ties.</summary>
    private static IEnumerable<ProjectSummary> Sorted(IEnumerable<ProjectSummary> projects, ProjectSort sort) => sort switch
    {
        ProjectSort.Tokens => projects.OrderByDescending(p => p.Combined.TotalTokens).ThenByDescending(p => p.Combined.CostUsd),
        ProjectSort.Runtime => projects.OrderByDescending(p => p.Combined.RuntimeSeconds).ThenByDescending(p => p.Combined.CostUsd),
        ProjectSort.ActiveDays => projects.OrderByDescending(p => p.Daily.Count(d => Dates.IsDayKey(d.Date))).ThenByDescending(p => p.Combined.CostUsd),
        ProjectSort.Name => projects.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
        _ => projects,
    };

    public UIElement Build()
    {
        var meta = ctx.State.Meta;
        var data = ctx.State.Current;
        if (data.Report is null && data.Error is not null && !data.Loading) return OverviewPage.ErrorView(meta, data.Error);
        var report = Placeholder.Real(data.Report) ?? Placeholder.Report(meta.Id);
        var page = new StackPanel { Padding = new Thickness(0, 34, 0, 0) };
        if (ReportState.IsEmpty(report))
        {
            page.Children.Add(Parts.EmptyState(meta, report.Diagnostics.Warnings));
            return page;
        }
        if (report.Projects.Count == 0)
        {
            page.Children.Add(Ui.Panel("No projects to show",
                "This agent recorded usage, but none of it could be attributed to a working directory. The Overview still has the totals.",
                null, new Border(), titleIsPage: true));
            return page;
        }

        var total = report.Global.Combined.CostUsd;
        var hidden = ctx.State.Hidden.For(meta.Id);

        var colors = ctx.Colors.For(meta.Id, report.Projects);
        var maxSlices = report.Settings.ProjectDonutSlices;
        // Spend and tokens side by side (owner's request, 2026-12-15): cache
        // reads are most of the tokens at a tenth of the price, so the two
        // rank projects differently. Same colours, so a project is found in both.
        // One hover across both rings: a project pointed at in one lights up in the other.
        var rings = new RingLink();
        var spendPanel = Ui.Panel("Share of spend", null, null,
            ShareChart(report.Projects, p => p.Combined.CostUsd, total, v => Format.Usd(v), hidden, colors, maxSlices, rings));
        var tokenPanel = Ui.Panel("Share of tokens", null, null,
            ShareChart(report.Projects, p => p.Combined.TotalTokens, report.Global.Combined.TotalTokens, Format.Tokens, hidden, colors, maxSlices, rings));
        // The column gap is the gap between stacked panels, as in By day of week / By time of day.
        var donuts = new Grid { ColumnSpacing = 22 };
        donuts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        donuts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        donuts.Children.Add(spendPanel);
        Grid.SetColumn(tokenPanel, 1);
        donuts.Children.Add(tokenPanel);
        Ui.Rise(donuts);
        page.Children.Add(donuts);

        // Hidden projects leave the LIST only; every total still counts them.
        var hiddenCount = report.Projects.Count(p => hidden.Contains(p.Id));
        var expanded = _showAll && hiddenCount > 0;
        var listed = expanded ? report.Projects : report.Projects.Where(p => !hidden.Contains(p.Id)).ToList();
        var own = ProjectSettings.Load(meta.Id);

        // Filter and sort (rulebook: ui, "Filters" and "Sorting a list or grid
        // of cards"): a search box across the row, the sort menu at its right,
        // a clear button at the end once either is set. Typing refills the
        // list only, so the box keeps focus.
        var cards = new Border();
        var filter = new TextBox
        {
            Text = _filter,
            PlaceholderText = "Filter projects",
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(12, 6, 8, 6),
            // The range menu's frame, so the two read as one row.
            Background = OnyxTheme.SurfaceBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            Foreground = OnyxTheme.TextBrush,
        };
        filter.Resources["TextControlBackgroundPointerOver"] = OnyxTheme.SurfaceBrush;
        filter.Resources["TextControlBackgroundFocused"] = OnyxTheme.SurfaceBrush;
        filter.Resources["TextControlBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        filter.Resources["TextControlBorderBrushFocused"] = OnyxTheme.AccentBrush;
        filter.Resources["TextControlForegroundPointerOver"] = OnyxTheme.TextBrush;
        filter.Resources["TextControlForegroundFocused"] = OnyxTheme.TextBrush;
        filter.Resources["TextControlPlaceholderForeground"] = OnyxTheme.TextFaintBrush;
        filter.Resources["TextControlPlaceholderForegroundPointerOver"] = OnyxTheme.TextFaintBrush;
        filter.Resources["TextControlPlaceholderForegroundFocused"] = OnyxTheme.TextFaintBrush;
        filter.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        filter.SelectionHighlightColor = OnyxTheme.AccentBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(filter, "Filter projects by name or folder");
        _search = filter;
        var sort = RangePicker.Menu();
        foreach (var option in SortOptions)
            sort.Items.Add(new ComboBoxItem { Content = SortLabel(option), Tag = option, FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Small) });
        sort.SelectedIndex = Array.IndexOf(SortOptions, _sort);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(sort, "Sort projects by");
        var clear = Ui.Button(new FontIcon { Glyph = "\uE894", FontSize = 13 }, padding: new Thickness(10, 7, 10, 7));
        Ui.SetTip(clear, "Clear filter and sort");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(clear, "Clear filter and sort");

        var grid = ctx.Prefs.ProjectsView == "grid";
        void Fill(bool rise)
        {
            var query = _filter.Trim();
            IEnumerable<ProjectSummary> shown = listed;
            if (query.Length > 0)
                shown = shown.Where(p => p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || (p.Cwd ?? p.Id).Contains(query, StringComparison.OrdinalIgnoreCase));
            var ordered = Sorted(shown, _sort).ToList();
            // List or Grid (as the siblings' Table | Grid): the same cards'
            // facts, the grid's smaller.
            // Four a row, as the score cards are (owner, 2026-12-18), stepping
            // down only where four would not fit.
            Panel host = grid ? new FitGrid(width => width > 900 ? 4 : width > 450 ? 2 : 1) { Gap = 14 } : new StackPanel();
            if (grid) host.Margin = new Thickness(0, 0, 0, 14);
            for (var i = 0; i < ordered.Count; i++)
            {
                var p = ordered[i];
                var card = grid
                    ? GridCard(meta, p, total, hidden.Contains(p.Id), colors[p.Id], report.Projects, own)
                    : ProjectCard(meta, p, total, hidden.Contains(p.Id), colors[p.Id], report.Projects, own);
                if (rise) Ui.Rise(card, Math.Min(i * (grid ? 22 : 40), 360));
                host.Children.Add(card);
            }
            cards.Child = host;
            if (ordered.Count == 0 && listed.Count > 0)
            {
                var none = Ui.Text($"No project matches “{query}”.{(hiddenCount > 0 && !expanded ? " Hidden projects are not searched." : "")}", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
                none.Margin = new Thickness(0, 4, 0, 14);
                cards.Child = none;
            }
            clear.Visibility = query.Length > 0 || _sort != ProjectSort.Spend ? Visibility.Visible : Visibility.Collapsed;
        }

        filter.TextChanged += (_, _) =>
        {
            _filter = filter.Text;
            Fill(rise: false);
        };
        sort.SelectionChanged += (_, _) =>
        {
            if (sort.SelectedItem is not ComboBoxItem { Tag: ProjectSort chosen }) return;
            _sort = chosen;
            Fill(rise: false);
        };
        clear.Click += (_, _) =>
        {
            filter.Text = "";
            sort.SelectedIndex = 0;
            filter.Focus(FocusState.Programmatic);
        };

        if (listed.Count > 1)
        {
            var toolbar = new Grid { ColumnSpacing = 10, Margin = new Thickness(0, 0, 0, 14) };
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.Children.Add(filter);
            Grid.SetColumn(clear, 1);
            toolbar.Children.Add(clear);
            Grid.SetColumn(sort, 2);
            sort.VerticalAlignment = VerticalAlignment.Stretch;
            toolbar.Children.Add(sort);
            // List | Grid, remembered (app-settings.json), at the row's right end.
            var view = OnyxSwitch.Of([("list", "List", "\uE8FD", "Show projects as a list"), ("grid", "Grid", "\uF0E2", "Show projects as a grid")],
                grid ? "grid" : "list", key =>
                {
                    ctx.Prefs.ProjectsView = key;
                    ctx.Prefs.Save();
                    // A rebuild, which keeps the filter and sort (fields of this page).
                    ctx.Redraw();
                });
            Grid.SetColumn(view, 3);
            toolbar.Children.Add(view);
            page.Children.Add(toolbar);
        }
        else _search = null;
        Fill(rise: true);
        page.Children.Add(cards);

        if (listed.Count == 0)
        {
            var note = Ui.Text(report.Projects.Count == 1 ? "Your only project is hidden." : $"All {Format.Count(report.Projects.Count)} projects are hidden.", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
            note.Margin = new Thickness(0, 4, 0, 14);
            page.Children.Add(note);
        }
        if (hiddenCount > 0)
        {
            var more = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 6, 0, 0) };
            var toggle = Ui.Button(expanded ? "Show fewer projects" : "Show all projects");
            toggle.Click += (_, _) =>
            {
                _showAll = !_showAll;
                Rebuild();
            };
            more.Children.Add(toggle);
            var count = Ui.Text($"{Format.Count(hiddenCount)} hidden", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
            count.VerticalAlignment = VerticalAlignment.Center;
            more.Children.Add(count);
            page.Children.Add(more);
        }
        return Placeholder.Real(data.Report) is null ? Skeleton.Apply(page) : page;
    }

    private void Rebuild() => ctx.Navigate(new Route(PageKind.Projects));

    /* --------------------------------------------------------------- Donut */

    /// <param name="maxSlices">Named slices before the rest become Others
    /// (<c>projectDonutSlices</c> in settings.json); past about nine the ring is
    /// slivers, which is why that is the default.</param>
    /// <param name="value">What a slice measures: spend or tokens. The ranking,
    /// and so which projects get a slice of their own, follows it.</param>
    private UIElement ShareChart(List<ProjectSummary> projects, Func<ProjectSummary, double> value, double total, Func<double, string> format,
        IReadOnlySet<string> hiddenIds, Dictionary<string, (string Hex, ProjectColorSource Source)> colors, int maxSlices, RingLink link)
    {
        var ranked = projects.Where(p => value(p) > 0).OrderByDescending(value).ToList();
        if (ranked.Count == 0 || total <= 0) return new Border();

        var listed = ranked.Where(p => !hiddenIds.Contains(p.Id)).ToList();
        var hidden = ranked.Where(p => hiddenIds.Contains(p.Id)).ToList();
        // At exactly one past the limit, "Others" would stand for one project:
        // show them all. A hidden project forces the remainder, and its slot
        // comes out of the named ones, so the legend never passes maxSlices + 1 rows.
        var collapse = hidden.Count > 0 || listed.Count > maxSlices + 1;
        var shown = collapse ? listed.Take(maxSlices).ToList() : listed;
        var rest = collapse ? listed.Skip(maxSlices).Concat(hidden).ToList() : [];

        // Onyx's donut, fed the app's own slices: a hidden project still counts
        // in the total, so it always folds into the remainder (Onyx: ui, "Hide,
        // do not delete"), which Donut.Slices has no notion of.
        var slices = shown.Select(p => new DonutSlice(p.Id, p.Name, value(p), colors[p.Id].Hex, Charts.ShareOf(value(p), total), false, 1, true)).ToList();
        if (rest.Count > 0)
        {
            var sum = rest.Sum(value);
            slices.Add(new DonutSlice(Donut.OthersId, hidden.Count == rest.Count ? "Hidden" : "Others", sum, "", Charts.ShareOf(sum, total), true, rest.Count, false));
        }

        var donut = new DonutChart(slices, format(total), $"across {ranked.Count} {(ranked.Count == 1 ? "project" : "projects")}", format,
            slice => ctx.Navigate(new Route(PageKind.Project, slice.Id)), size: 240);
        donut.HorizontalAlignment = HorizontalAlignment.Center;

        // The legend: one column under the ring, in ranking order. At half the
        // page's width, a column beside the ring left names about 120px.
        var rows = new List<Grid>();
        foreach (var slice in slices)
        {
            var row = new Grid { ColumnSpacing = 11, Padding = new Thickness(2, 6, 8, 6), Background = OnyxTheme.TransparentBrush, Tag = slice.Id };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(170) };
            row.Children.Add(Ui.Swatch(OnyxTheme.Parse(slice.Color) ?? OnyxTheme.SeriesOtherColor, 10));
            // A monogram here would draw "O" and read as a project called Others.
            UIElement mark = slice.Remainder
                ? Center(Ui.Text($"+{slice.Count}", TextStyle.Caption, 620, OnyxTheme.TextFaintBrush, numeric: true))
                : ProjectLogoView.Create(slice.Name, ctx.Logos.PathFor(ctx.State.Provider, slice.Name), 22);
            Grid.SetColumn((FrameworkElement)mark, 1);
            row.Children.Add(mark);
            var name = Ui.Text(slice.Name, TextStyle.Small, 550);
            name.VerticalAlignment = VerticalAlignment.Center;
            // As wide as the name, not the column: the row's blank space then
            // shows the hand, and only the text itself the I-beam.
            name.HorizontalAlignment = HorizontalAlignment.Left;
            Ui.SetTip(name, slice.Name);
            Grid.SetColumn(name, 2);
            row.Children.Add(name);
            var amount = Ui.Text(format(slice.Value), TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true);
            amount.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(amount, 3);
            row.Children.Add(amount);
            var share = Ui.Text($"{slice.Share:0.0}%", TextStyle.Small, 620, numeric: true);
            share.HorizontalAlignment = HorizontalAlignment.Right;
            share.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(share, 4);
            row.Children.Add(share);
            var id = slice.Id;
            row.PointerEntered += (_, _) => link.Show(id);
            row.PointerExited += (_, _) => link.Show(null);
            if (!slice.Remainder)
            {
                // A row opens its project, as its slice does. handledEventsToo:
                // the selectable name marks a tap as handled.
                row.AddHandler(UIElement.TappedEvent, new TappedEventHandler((_, _) => ctx.Navigate(new Route(PageKind.Project, id))), handledEventsToo: true);
                OnyxCursor.Hand(row);
                row.IsTabStop = true;
                row.UseSystemFocusVisuals = true;
                row.KeyDown += (_, e) =>
                {
                    if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space) ctx.Navigate(new Route(PageKind.Project, id));
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, $"Open {slice.Name}, {format(slice.Value)}, {slice.Share:0.0}%");
            }
            rows.Add(row);
        }
        donut.Hovered += i => link.Show(i < 0 ? null : slices[i].Id);
        link.Add(donut, rows, slices);

        var layout = new StackPanel { Spacing = 20 };
        layout.Children.Add(donut);
        var legend = new StackPanel();
        foreach (var row in rows) legend.Children.Add(row);
        layout.Children.Add(legend);
        return layout;
    }

    /// <summary>
    /// The two rings' shared hover. A project named in one ring may sit in the
    /// other's Others (each ranks by its own measure): then Others lights up.
    /// </summary>
    private sealed class RingLink
    {
        private readonly List<(DonutChart Donut, List<Grid> Rows, List<DonutSlice> Slices)> _rings = [];

        public void Add(DonutChart donut, List<Grid> rows, List<DonutSlice> slices) => _rings.Add((donut, rows, slices));

        public void Show(string? id)
        {
            foreach (var (donut, rows, slices) in _rings)
            {
                var index = id is null ? -1 : slices.FindIndex(s => s.Id == id);
                if (id is not null && index < 0) index = slices.FindIndex(s => s.Remainder);
                donut.Highlight(index);
                Dim(rows, index < 0 ? null : slices[index].Id);
            }
        }
    }

    private static void Dim(List<Grid> rows, string? active)
    {
        foreach (var row in rows)
        {
            row.Opacity = active is null || (string)row.Tag == active ? 1 : 0.34;
            if ((string)row.Tag == active) row.Background = OnyxTheme.SurfaceHoverBrush;
            else if (active is null) row.Background = OnyxTheme.TransparentBrush;
        }
    }

    private static FrameworkElement Center(FrameworkElement e)
    {
        e.HorizontalAlignment = HorizontalAlignment.Center;
        e.VerticalAlignment = VerticalAlignment.Center;
        return e;
    }

    /* --------------------------------------------------------- Project card */

    private Border ProjectCard(ProviderMeta meta, ProjectSummary project, double total, bool isHidden, (string Hex, ProjectColorSource Source) color,
        List<ProjectSummary> all, ProjectConfig own)
    {
        var share = total > 0 ? project.Combined.CostUsd / total * 100 : 0;
        var content = new StackPanel();

        var top = new Grid { ColumnSpacing = 20 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // A Grid, not a horizontal StackPanel, so a long name or path is
        // ellipsised at the column's edge instead of running under the figures.
        var identity = new Grid { ColumnSpacing = 14 };
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        identity.Children.Add(ProjectLogoView.Create(project.Name, ctx.Logos.PathFor(meta.Id, project.Name)));
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(names, 1);
        // Left-aligned, so the name's star column is as wide as the name until
        // the space runs out, then ellipsises with the pill and marks beside it.
        var nameLine = new Grid { ColumnSpacing = 10, HorizontalAlignment = HorizontalAlignment.Left };
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var nameText = Ui.Text(project.Name, TextStyle.H2, 620, spacing: -0.015);
        Ui.SetTip(nameText, project.Name);
        nameLine.Children.Add(nameText);
        if (isHidden)
        {
            var pill = Ui.Pill("Hidden", OnyxTheme.TextDimBrush, OnyxTheme.BorderStrongBrush);
            Grid.SetColumn(pill, 1);
            nameLine.Children.Add(pill);
        }
        if (project.Agents is { } agents)
        {
            // Which agents worked on it: their marks, each with its share.
            var marks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            foreach (var agent in agents)
            {
                var mark = AgentMark.Create(agent.Provider, 18);
                Ui.SetTip(mark, $"{Providers.Get(agent.Provider).Label} · {Format.Usd(agent.Combined.CostUsd)}");
                marks.Children.Add(mark);
            }
            Grid.SetColumn(marks, 2);
            nameLine.Children.Add(marks);
        }
        names.Children.Add(nameLine);
        var path = Ui.Text(project.Cwd ?? project.Id, TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
        path.Margin = new Thickness(0, 4, 0, 0);
        path.HorizontalAlignment = HorizontalAlignment.Left;
        Ui.SetTip(path, project.Cwd ?? project.Id);
        names.Children.Add(path);
        identity.Children.Add(names);
        top.Children.Add(identity);

        var figures = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var cost = CountUp.Apply(Ui.Text("", TextStyle.Stat, 640, OnyxTheme.AccentBrush, numeric: true), project.Combined.CostUsd, v => Format.Usd(v));
        cost.HorizontalAlignment = HorizontalAlignment.Right;
        figures.Children.Add(cost);
        var pct = Ui.Text($"{share:0.0}% of total", TextStyle.Small, 400, OnyxTheme.TextFaintBrush, numeric: true);
        pct.HorizontalAlignment = HorizontalAlignment.Right;
        figures.Children.Add(pct);
        Grid.SetColumn(figures, 1);
        top.Children.Add(figures);
        content.Children.Add(top);

        var bar = ModelBar(project);
        bar.Margin = new Thickness(0, 16, 0, 13);
        content.Children.Add(bar);

        var stats = new Grid();
        stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stats.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 22 };
        left.Children.Add(Ui.Text($"{Format.Tokens(project.Combined.TotalTokens)} tokens", TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true));
        left.Children.Add(Ui.Text(Format.Duration(project.Combined.RuntimeSeconds), TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true));
        left.Children.Add(Ui.Text(Plural(project.Sessions.Count, "session"), TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true));
        left.Children.Add(Ui.Text(Plural(project.Daily.Count(d => Dates.IsDayKey(d.Date)), "active day"), TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true));
        stats.Children.Add(left);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        // A link's label, not content: no text selection, so the card's hand shows over it.
        right.Children.Add(Ui.Text("View breakdown →", TextStyle.Small, 550, OnyxTheme.AccentBrush, selectable: false));
        right.Children.Add(Menu(meta, project, isHidden, color, all, own));
        Grid.SetColumn(right, 1);
        stats.Children.Add(right);
        content.Children.Add(stats);

        var card = Ui.Card(content, new Thickness(26, 22, 26, 22), hover: true);
        card.Background = Tint(color.Hex);
        Skeleton.Card(card);
        card.Margin = new Thickness(0, 0, 0, 14);
        LinkCard(card, meta, project, isHidden, share);
        return card;
    }

    /// <summary>
    /// The card's surface with a little of the project's colour in it (the
    /// owner's pick over a bar down the edge, 2026-12-18): enough to match a
    /// card to its ring, little enough that every text colour keeps
    /// its contrast (measured against the mixed colour, not the surface).
    /// </summary>
    private static SolidColorBrush Tint(string hex)
    {
        var c = OnyxTheme.Parse(hex) ?? OnyxTheme.SeriesOtherColor;
        var b = OnyxTheme.SurfaceBrush.Color;
        // The most that keeps faint text at 4.5:1 for the brightest colour
        // ProjectColors allows (measured 2026-12-18: 4.55 dark, 5.2 light).
        var a = OnyxTheme.IsLight ? 0.08 : 0.06;
        byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * a);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255, Mix(b.R, c.R), Mix(b.G, c.G), Mix(b.B, c.B)));
    }

    /// <summary>
    /// The bar under a project: each model's share of the project's tokens.
    /// 12px since 0.22.0 (it was 7, too thin to point at a model).
    /// </summary>
    private static Grid ModelBar(ProjectSummary project)
    {
        var bar = new Grid { Height = 12, CornerRadius = new CornerRadius(6), Background = OnyxTheme.SurfaceInsetBrush };
        foreach (var (model, cell) in project.PerModel.OrderByDescending(kv => kv.Value.TotalTokens))
        {
            var part = project.Combined.TotalTokens > 0 ? (double)cell.TotalTokens / project.Combined.TotalTokens : 0;
            if (part <= 0) continue;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
            var segment = new Border { Background = AgentTheme.ModelBrush(model) };
            Ui.SetTip(segment, $"{Format.Model(model)} · {part * 100:0.0}%");
            Grid.SetColumn(segment, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(segment);
        }
        return bar;
    }

    /// <summary>
    /// A grid card: the list card's facts, stacked to fit a column of about
    /// 250px. Logo and menu, name, spend and share, the model bar, tokens and
    /// active days.
    /// </summary>
    private Border GridCard(ProviderMeta meta, ProjectSummary project, double total, bool isHidden, (string Hex, ProjectColorSource Source) color,
        List<ProjectSummary> all, ProjectConfig own)
    {
        var share = total > 0 ? project.Combined.CostUsd / total * 100 : 0;
        var stack = new StackPanel();
        var top = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = ProjectLogoView.Create(project.Name, ctx.Logos.PathFor(meta.Id, project.Name), 40);
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        top.Children.Add(logo);
        var menu = Menu(meta, project, isHidden, color, all, own);
        menu.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(menu, 1);
        top.Children.Add(menu);
        stack.Children.Add(top);

        var nameLine = new Grid { ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Left };
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = Ui.Text(project.Name, TextStyle.Body, 600);
        Ui.SetTip(name, project.Name);
        nameLine.Children.Add(name);
        if (isHidden)
        {
            var pill = Ui.Pill("Hidden", OnyxTheme.TextDimBrush, OnyxTheme.BorderStrongBrush);
            Grid.SetColumn(pill, 1);
            nameLine.Children.Add(pill);
        }
        stack.Children.Add(nameLine);

        var cost = CountUp.Apply(Ui.Text("", TextStyle.H2, 650, OnyxTheme.AccentBrush, -0.02, numeric: true), project.Combined.CostUsd, v => Format.Usd(v));
        cost.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(cost);
        stack.Children.Add(Ui.Text($"{share:0.0}% of total", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, numeric: true));
        var bar = ModelBar(project);
        bar.Margin = new Thickness(0, 12, 0, 10);
        stack.Children.Add(bar);
        var days = project.Daily.Count(d => Dates.IsDayKey(d.Date));
        stack.Children.Add(Ui.Text($"{Format.Tokens(project.Combined.TotalTokens)} tokens · {Plural(days, "active day")}", TextStyle.Caption, 400, OnyxTheme.TextDimBrush, numeric: true));

        var card = Ui.Card(stack, new Thickness(18, 18, 18, 16), hover: true);
        card.Background = Tint(color.Hex);
        Skeleton.Card(card);
        LinkCard(card, meta, project, isHidden, share);
        return card;
    }

    /// <summary>Everything that makes a card (list or grid) open its project, take a logo, and show it is hidden.</summary>
    private void LinkCard(Border card, ProviderMeta meta, ProjectSummary project, bool isHidden, double share)
    {
        if (isHidden)
        {
            // Marked by a pill and a brighter edge, never by fading: most of a
            // card's text is TextFaint, which fails contrast the moment it dims.
            Ui.SetRestBorder(card, OnyxTheme.BorderStrongBrush);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(card, $"{project.Name}, {Format.Usd(project.Combined.CostUsd)}, {share:0.0}% of total");
        // handledEventsToo: selectable text marks a tap as handled, which made
        // clicking the project's NAME do nothing. A tap still opens the project
        // wherever it lands; a drag across the text is not a tap, so selecting
        // and copying still works.
        card.AddHandler(UIElement.TappedEvent, new TappedEventHandler((_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && IsInsideButton(source, card)) return;
            ctx.Navigate(new Route(PageKind.Project, project.Id));
        }), handledEventsToo: true);
        card.IsTabStop = true;
        OnyxCursor.Hand(card);
        // Without this a Border takes focus invisibly: Tab reached the card and
        // Enter opened it, but nothing showed where focus was.
        card.UseSystemFocusVisuals = true;
        card.FocusVisualMargin = new Thickness(-3);        card.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space) ctx.Navigate(new Route(PageKind.Project, project.Id));
        };
        EnableLogoDrop(card, meta, project);
    }

    private static string Plural(int count, string noun) => $"{Format.Count(count)} {noun}{(count == 1 ? "" : "s")}";

    private static bool IsInsideButton(DependencyObject source, DependencyObject stop)
    {
        for (var current = source; current is not null && current != stop; current = VisualTreeHelper.GetParent(current))
        {
            if (current is ButtonBase) return true;
        }
        return false;
    }

    /// <summary>
    /// The card's options: its colour, its name, merging it into another project
    /// (and separating what was merged into it), hiding it from this list (a
    /// view preference - its spend still counts everywhere), and its logo.
    /// </summary>
    /// <param name="own">The merges and names set from this page, which are the
    /// ones it can undo; <c>projects.json</c>'s are edited there.</param>
    private Button Menu(ProviderMeta meta, ProjectSummary project, bool isHidden, (string Hex, ProjectColorSource Source) color,
        List<ProjectSummary> all, ProjectConfig own)
    {
        var dots = new FontIcon { Glyph = "", FontSize = 14, Foreground = OnyxTheme.TextFaintBrush };
        var button = new Button
        {
            Content = dots,
            Width = 30,
            Height = 26,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.TransparentBrush,
            CornerRadius = new CornerRadius(7),
        };
        OnyxCursor.Hand(button);
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.SurfaceHoverBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.BorderStrongBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Options for {project.Name}");

        var flyout = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var recolour = new MenuFlyoutItem { Text = "Change colour…", Icon = new FontIcon { Glyph = "\uE790", Foreground = new SolidColorBrush(AgentTheme.Stored(color.Hex)) } };
        Ui.SetTip(recolour, "How it is drawn in the charts. " + SourceNote(color.Source));
        // After the menu has closed: a flyout cannot open from inside another's Click.
        recolour.Click += (_, _) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() => ColorEditor(meta, project, color).ShowAt(button));
        flyout.Items.Add(recolour);
        var rename = new MenuFlyoutItem { Text = "Rename…", Icon = new FontIcon { Glyph = "\uE8AC" } };
        Ui.SetTip(rename, "The name shown in this app. Nothing on disk is renamed.");
        rename.Click += (_, _) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() => RenameEditor(meta, project, own).ShowAt(button));
        flyout.Items.Add(rename);
        var others = all.Where(p => p.Id != project.Id).ToList();
        if (others.Count > 0)
        {
            var mergeInto = new MenuFlyoutItem { Text = "Merge into…", Icon = new FontIcon { Glyph = "\uE71B" } };
            Ui.SetTip(mergeInto, "Counts it as part of another project, under that one's name.");
            mergeInto.Click += (_, _) => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() => MergeEditor(meta, project, others).ShowAt(button));
            flyout.Items.Add(mergeInto);
        }
        // Only what this page merged can be separated here.
        var separable = project.MergedFrom.Where(source => own.Merge.ContainsKey(source)).ToList();
        foreach (var source in separable)
        {
            var unmerge = new MenuFlyoutItem
            {
                Text = separable.Count == 1 ? "Unmerge" : $"Unmerge {source}",
                Icon = new FontIcon { Glyph = "\uE8C6" },
            };
            // The combined view merges finished reports, so its merges undo whole;
            // an agent's archive keeps a merged day merged.
            Ui.SetTip(unmerge, meta.IsCombined
                ? $"Lists {source} as a project of its own again."
                : $"Lists {source} as a project of its own again. Days whose transcripts are already gone stay with {project.Name}.");
            unmerge.Click += (_, _) => Guard(() =>
            {
                ProjectSettings.SaveMerge(meta.Id, source, null);
                _ = ctx.State.ApplyProjectSettings(meta.Id);
            });
            flyout.Items.Add(unmerge);
        }
        var hide = new MenuFlyoutItem
        {
            Text = isHidden ? "Show in project list" : "Hide from project list",
            Icon = new FontIcon { Glyph = isHidden ? "" : "" },
        };
        Ui.SetTip(hide, isHidden ? "Lists it again. Nothing else changes." : "Its spend still counts in every total.");
        hide.Click += (_, _) => Guard(() =>
        {
            ctx.State.Hidden.Set(meta.Id, project.Id, !isHidden);
            Rebuild();
        });
        flyout.Items.Add(hide);
        flyout.Items.Add(new MenuFlyoutSeparator());
        var setLogo = new MenuFlyoutItem { Text = "Set logo…", Icon = new FontIcon { Glyph = "" } };
        setLogo.Click += async (_, _) => await PickLogo(meta, project);
        flyout.Items.Add(setLogo);
        // In All agents, a logo borrowed from an agent's folder is not this view's to delete.
        if (ctx.Logos.OwnPathFor(meta.Id, project.Name) is not null)
        {
            var remove = new MenuFlyoutItem { Text = "Remove logo", Icon = new FontIcon { Glyph = "" } };
            remove.Click += (_, _) => Guard(() => ctx.Logos.RemoveLogo(meta.Id, project.Name));
            flyout.Items.Add(remove);
        }
        var open = new MenuFlyoutItem { Text = "Open logos folder", Icon = new FontIcon { Glyph = "" } };
        open.Click += (_, _) => Shell.OpenFolder(AppPaths.LogoDir(meta.Id));
        flyout.Items.Add(open);
        button.Flyout = Ui.Menu(flyout);
        return button;
    }

    private static string SourceNote(ProjectColorSource source) => source switch
    {
        ProjectColorSource.Custom => "Chosen by you.",
        ProjectColorSource.Logo => "Taken from its logo.",
        _ => "Picked automatically - it has no logo.",
    };

    /// <summary>
    /// The colour editor: WinUI's own colour picker, which carries a hex field
    /// for entering one exactly, then Save / Reset / Cancel. A save redraws; it
    /// never re-parses, since a colour is a view preference.
    /// </summary>
    private Flyout ColorEditor(ProviderMeta meta, ProjectSummary project, (string Hex, ProjectColorSource Source) color)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var root = new StackPanel { Spacing = 10, Width = 300 };
        root.Children.Add(Ui.Text($"Colour for {project.Name}", TextStyle.Small, 600));
        var picker = new ColorPicker
        {
            Color = AgentTheme.Stored(color.Hex),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            IsColorSliderVisible = true,
            IsColorChannelTextInputVisible = false,
            IsHexInputVisible = true,
            ColorSpectrumShape = ColorSpectrumShape.Box,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, $"Colour for {project.Name}");
        root.Children.Add(picker);
        var note = SourceNote(color.Source);
        if (color.Source == ProjectColorSource.Custom) note += " Reset goes back to the logo colour, or an automatic one.";
        root.Children.Add(Ui.Paragraph(note));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var save = Ui.Button("Save", primary: true, padding: new Thickness(13, 6, 13, 6));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(save, "Save colour");
        save.Click += (_, _) =>
        {
            var c = picker.Color;
            flyout.Hide();
            Guard(() =>
            {
                ctx.Colors.Save(meta.Id, project.Id, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
                Rebuild();
            });
        };
        actions.Children.Add(save);
        if (color.Source == ProjectColorSource.Custom)
        {
            var reset = Ui.Button("Reset", padding: new Thickness(13, 6, 13, 6));
            reset.Click += (_, _) =>
            {
                flyout.Hide();
                Guard(() =>
                {
                    ctx.Colors.Save(meta.Id, project.Id, null);
                    Rebuild();
                });
            };
            actions.Children.Add(reset);
        }
        var cancel = Ui.Button("Cancel", padding: new Thickness(13, 6, 13, 6));
        cancel.Click += (_, _) => flyout.Hide();
        actions.Children.Add(cancel);
        root.Children.Add(actions);
        flyout.Content = root;
        return flyout;
    }

    /// <summary>
    /// The project's display name. A label only: the folder, the project's id
    /// and its history stay as they are, and its colour and hidden state are
    /// kept by id, so they survive a rename. Its logo is matched by this name.
    /// </summary>
    private Flyout RenameEditor(ProviderMeta meta, ProjectSummary project, ProjectConfig own)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var root = new StackPanel { Spacing = 10, Width = 340 };
        root.Children.Add(Ui.Text("Display name", TextStyle.Small, 600));
        var box = new TextBox
        {
            Text = project.Name,
            MaxLength = ProjectSettings.MaxNameLength,
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"Display name for {project.Name}");
        root.Children.Add(box);
        root.Children.Add(Ui.Paragraph(
            $"Only this app's label changes - the folder ({project.Cwd ?? project.Id}) is left as it is. Logos are matched by this name."));
        var error = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;

        void Save(string? name)
        {
            try
            {
                ProjectSettings.SaveName(meta.Id, project.Id, name);
                flyout.Hide();
                _ = ctx.State.ApplyProjectSettings(meta.Id);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                error.Text = ex.Message;
                error.Visibility = Visibility.Visible;
            }
        }

        var small = new Thickness(13, 6, 13, 6);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var save = Ui.Button("Save", primary: true, padding: small);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(save, "Save name");
        save.Click += (_, _) => Save(box.Text);
        actions.Children.Add(save);
        if (own.DisplayNames.ContainsKey(project.Id))
        {
            var reset = Ui.Button("Reset", padding: small);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(reset, "Reset name");
            Ui.SetTip(reset, "Goes back to the name taken from its folder.");
            reset.Click += (_, _) => Save(null);
            actions.Children.Add(reset);
        }
        var cancel = Ui.Button("Cancel", padding: small);
        cancel.Click += (_, _) => flyout.Hide();
        actions.Children.Add(cancel);
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            Save(box.Text);
        };
        root.Children.Add(actions);
        root.Children.Add(error);
        flyout.Content = root;
        flyout.Opened += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        };
        return flyout;
    }

    /// <summary>
    /// Folds this project into another. Its usage, sessions and history join
    /// the target's, under the target's name; no total changes. Undone from the
    /// target's menu.
    /// </summary>
    private Flyout MergeEditor(ProviderMeta meta, ProjectSummary project, List<ProjectSummary> others)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var root = new StackPanel { Spacing = 10, Width = 380 };
        root.Children.Add(Ui.Text($"Merge {project.Name} into", TextStyle.Small, 600));
        var picker = new ComboBox
        {
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = "Choose a project",
        };
        OnyxCursor.Hand(picker);
        picker.Resources["ComboBoxDropDownBackground"] = OnyxTheme.PopoverBrush;
        picker.Resources["ComboBoxDropDownBorderBrush"] = OnyxTheme.BorderStrongBrush;
        foreach (var other in others.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            // Two projects can share a name; the path tells them apart.
            var item = new StackPanel();
            item.Children.Add(Ui.Text(other.Name, TextStyle.Small, 550, selectable: false));
            item.Children.Add(Ui.Text(other.Cwd ?? other.Id, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, selectable: false));
            var entry = new ComboBoxItem { Content = item, Tag = other.Id };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(entry, $"{other.Name}, {other.Cwd ?? other.Id}");
            picker.Items.Add(entry);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, $"Project to merge {project.Name} into");
        root.Children.Add(picker);
        root.Children.Add(Ui.Paragraph(meta.IsCombined
            ? "Its spend, sessions and history become part of the chosen project, under that project's name, in All agents only: each agent's own page is unchanged. Unmerge it from the chosen project's ⋯ menu."
            : "Its spend, sessions and history become part of the chosen project, under that project's name. Totals do not change, and nothing on disk is touched. Unmerge it from the chosen project's ⋯ menu; days whose transcripts are already gone stay merged."));
        var error = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
        error.Visibility = Visibility.Collapsed;

        var small = new Thickness(13, 6, 13, 6);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var merge = Ui.Button("Merge", primary: true, padding: small);
        merge.IsEnabled = false;
        picker.SelectionChanged += (_, _) => merge.IsEnabled = picker.SelectedItem is ComboBoxItem;
        merge.Click += (_, _) =>
        {
            if (picker.SelectedItem is not ComboBoxItem { Tag: string target }) return;
            try
            {
                ProjectSettings.SaveMerge(meta.Id, project.Id, target);
                flyout.Hide();
                _ = ctx.State.ApplyProjectSettings(meta.Id);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                error.Text = ex.Message;
                error.Visibility = Visibility.Visible;
            }
        };
        actions.Children.Add(merge);
        var cancel = Ui.Button("Cancel", padding: small);
        cancel.Click += (_, _) => flyout.Hide();
        actions.Children.Add(cancel);
        root.Children.Add(actions);
        root.Children.Add(error);
        flyout.Content = root;
        return flyout;
    }

    private async Task PickLogo(ProviderMeta meta, ProjectSummary project)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker { ViewMode = Windows.Storage.Pickers.PickerViewMode.Thumbnail };
        foreach (var ext in ProjectLogos.Extensions) picker.FileTypeFilter.Add(ext);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(ctx.Window));
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        Guard(() => ctx.Logos.SetLogo(meta.Id, project.Name, file.Path));
    }

    /// <summary>Drop an image on a card to make it that project's logo.</summary>
    private void EnableLogoDrop(Border card, ProviderMeta meta, ProjectSummary project)
    {
        card.AllowDrop = true;
        card.DragOver += (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = $"Set as the logo for {project.Name}";
            card.BorderBrush = OnyxTheme.AccentBrush;
        };
        card.DragLeave += (_, _) => card.BorderBrush = Ui.RestBorder(card);
        card.Drop += async (_, e) =>
        {
            card.BorderBrush = Ui.RestBorder(card);
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var items = await e.DataView.GetStorageItemsAsync();
            var file = items.OfType<StorageFile>().FirstOrDefault(f => Array.IndexOf(ProjectLogos.Extensions, Path.GetExtension(f.Path).ToLowerInvariant()) >= 0);
            if (file is not null) Guard(() => ctx.Logos.SetLogo(meta.Id, project.Name, file.Path));
        };
    }

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _ = Shell.ShowMessage(ctx.Window, "Could not save", ex.Message);
        }
    }
}
