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
    private readonly ProjectMenu _menu = new(ctx, () => ctx.Navigate(new Route(PageKind.Projects)));
    private bool _showAll;
    // Cards rise once, when the page is first seen; a refresh or a hide redraws them in place.
    private bool _seen;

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

        var rise = !_seen;
        _seen = Placeholder.Real(data.Report) is not null;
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
        if (rise) Ui.Rise(donuts);
        page.Children.Add(donuts);

        // Hidden projects leave the LIST only; every total still counts them.
        // List | Grid redraws the list alone, never the rings above it.
        page.Children.Add(OnyxRedrawable.Of((redraw, first) =>
            ProjectList(meta, report, total, hidden, colors, redraw, first && rise)));
        return Placeholder.Real(data.Report) is null ? Skeleton.Apply(page) : page;
    }

    /// <summary>
    /// The filter row, the projects, and the button that opens the hidden ones
    /// below itself. Opening touches nothing already on the page: the hidden
    /// cards are built then, and only they appear.
    /// </summary>
    private StackPanel ProjectList(ProviderMeta meta, UsageReport report, double total, IReadOnlySet<string> hidden,
        Dictionary<string, (string Hex, ProjectColorSource Source)> colors, Action redraw, bool rise)
    {
        var page = new StackPanel();
        var visible = report.Projects.Where(p => !hidden.Contains(p.Id)).ToList();
        var tucked = report.Projects.Where(p => hidden.Contains(p.Id)).ToList();
        var own = ProjectSettings.Load(meta.Id);
        bool Open() => _showAll && tucked.Count > 0;

        // Filter and sort (rulebook: ui, "Filters" and "Sorting a list or grid
        // of cards"): a search box across the row, the sort menu at its right,
        // a clear button at the end once either is set. Typing refills the
        // list only, so the box keeps focus.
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
        var clear = Ui.Button(new FontIcon { Glyph = "\uE894", FontSize = 13 }, padding: new Thickness(10, 7, 10, 7));
        Ui.SetTip(clear, "Clear filter and sort");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(clear, "Clear filter and sort");

        var grid = ctx.Prefs.ProjectsView == "grid";
        var cards = new Border();
        // Below the button, whatever the sort (rulebook: ui, "Hide, do not delete").
        var opened = new Border { Margin = new Thickness(0, 20, 0, 0) };
        var none = Ui.Text("", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
        none.Margin = new Thickness(0, 4, 0, 14);

        List<ProjectSummary> Matching(IEnumerable<ProjectSummary> projects)
        {
            var query = _filter.Trim();
            if (query.Length > 0)
                projects = projects.Where(p => p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || (p.Cwd ?? p.Id).Contains(query, StringComparison.OrdinalIgnoreCase));
            return Sorted(projects, _sort).ToList();
        }
        Panel Cards(List<ProjectSummary> projects, bool rising)
        {
            // List or Grid (as the siblings' Table | Grid): the same cards'
            // facts, the grid's smaller.
            // Four a row, as the score cards are (owner, 2026-12-18), stepping
            // down only where four would not fit.
            Panel host = grid
                ? new FitGrid(width => width > 900 ? 4 : width > 450 ? 2 : 1) { Gap = 14, Margin = new Thickness(0, 0, 0, 14) }
                : new StackPanel();
            for (var i = 0; i < projects.Count; i++)
            {
                var p = projects[i];
                var card = grid
                    ? GridCard(meta, p, total, hidden.Contains(p.Id), colors[p.Id], report.Projects, own)
                    : ProjectCard(meta, p, total, hidden.Contains(p.Id), colors[p.Id], report.Projects, own);
                if (rising) Ui.Rise(card, Math.Min(i * (grid ? 22 : 40), 360));
                host.Children.Add(card);
            }
            return host;
        }
        void FillHidden()
        {
            opened.Child = Open() ? Cards(Matching(tucked), false) : null;
            opened.Visibility = Open() ? Visibility.Visible : Visibility.Collapsed;
        }
        void Tell()
        {
            var query = _filter.Trim();
            var found = Matching(visible).Count > 0 || (Open() && Matching(tucked).Count > 0);
            none.Text = $"No project matches “{query}”.{(tucked.Count > 0 && !Open() ? " Hidden projects are not searched." : "")}";
            none.Visibility = query.Length > 0 && !found ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = query.Length > 0 || _sort != ProjectSort.Spend ? Visibility.Visible : Visibility.Collapsed;
        }
        void Fill(bool rising)
        {
            cards.Child = Cards(Matching(visible), rising);
            FillHidden();
            Tell();
        }

        filter.TextChanged += (_, _) =>
        {
            _filter = filter.Text;
            Fill(false);
        };
        var sort = new OnyxPicker("Sort projects by", [.. SortOptions.Select(SortLabel)], Array.IndexOf(SortOptions, _sort), i =>
        {
            _sort = SortOptions[i];
            Fill(false);
        });
        clear.Click += (_, _) =>
        {
            filter.Text = "";
            sort.Choose(0);
            filter.Focus(FocusState.Programmatic);
        };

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
                // Redraws the list alone; the filter and sort are fields of this page.
                redraw();
            });
        Grid.SetColumn(view, 3);
        toolbar.Children.Add(view);
        page.Children.Add(toolbar);
        // One project needs no filter; opening the hidden ones can make it several.
        void Bar()
        {
            var several = (Open() ? report.Projects.Count : visible.Count) > 1;
            toolbar.Visibility = several ? Visibility.Visible : Visibility.Collapsed;
            _search = several ? filter : null;
        }
        Bar();
        Fill(rise);
        page.Children.Add(cards);
        page.Children.Add(none);

        if (visible.Count == 0)
        {
            var note = Ui.Text(report.Projects.Count == 1 ? "Your only project is hidden." : $"All {Format.Count(report.Projects.Count)} projects are hidden.", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
            note.Margin = new Thickness(0, 4, 0, 14);
            page.Children.Add(note);
        }
        if (tucked.Count > 0)
        {
            var more = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 6, 0, 0) };
            var toggle = new Disclosure(Ui.Button(""));
            void Label() => toggle.Set(Open() ? "Show fewer projects" : "Show all projects", Open());
            Label();
            toggle.Button.Click += (_, _) =>
            {
                _showAll = !_showAll;
                Label();
                Bar();
                FillHidden();
                Tell();
                if (Open()) Ui.Reveal(opened);
            };
            more.Children.Add(toggle.Button);
            var count = Ui.Text($"{Format.Count(tucked.Count)} hidden", TextStyle.Small, 400, OnyxTheme.TextFaintBrush);
            count.VerticalAlignment = VerticalAlignment.Center;
            more.Children.Add(count);
            page.Children.Add(more);
            page.Children.Add(opened);
        }
        return page;
    }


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
            var lit = (string)row.Tag == active;
            if (lit) row.Background = OnyxTheme.HoverFillBrush;
            else if (active is null) row.Background = OnyxTheme.TransparentBrush;
            // The "+3" of Others: faint text is too weak on the hover fill.
            if (row.Children[1] is TextBlock count) count.Foreground = lit ? OnyxTheme.TextDimBrush : OnyxTheme.TextFaintBrush;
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
        right.Children.Add(_menu.Create(meta, project, isHidden, color, all, own));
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
        var menu = _menu.Create(meta, project, isHidden, color, all, own);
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
            if (file is not null) _menu.Guard(() => ctx.Logos.SetLogo(meta.Id, project.Name, file.Path));
        };
    }
}
