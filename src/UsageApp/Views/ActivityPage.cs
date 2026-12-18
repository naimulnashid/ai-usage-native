using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.Charting;
using UsageApp.Controls;
using UsageApp.Theme;
using UsageCore.View;

namespace UsageApp.Views;

/// <summary>
/// The heat map over every recorded day: the six-month strip repeated
/// downwards, oldest first, so more history makes the page taller rather than
/// the cells smaller. For the agent (from the overview) or, with a project id,
/// for one project (from its page) - the same page at two scopes.
/// </summary>
public sealed class ActivityPage(PageContext ctx, string? projectId = null, bool tokens = false) : IPage
{
    public Route Back { get; } = projectId is null ? new(PageKind.Overview) : new(PageKind.Project, projectId);

    public UIElement Build()
    {
        var meta = ctx.State.Meta;
        var data = ctx.State.Current;
        var page = new StackPanel { Padding = new Thickness(0, 26, 0, 0) };
        var project = projectId is null ? null : (Placeholder.Real(data.Report) ?? Placeholder.Report(meta.Id, projectId)).Projects.FirstOrDefault(p => p.Id == projectId);
        page.Children.Add(Ui.Link(projectId is null ? "← Overview" : $"← {project?.Name ?? "Project"}", () => ctx.Navigate(Back)));

        if (data.Report is null && data.Error is not null && !data.Loading) return OverviewPage.ErrorView(meta, data.Error);
        var report = Placeholder.Real(data.Report) ?? Placeholder.Report(meta.Id, projectId);
        if (ReportState.IsEmpty(report))
        {
            page.Children.Add(Parts.EmptyState(meta, report.Diagnostics.Warnings));
            return page;
        }

        if (projectId is not null && project is null)
        {
            var notice = Parts.Notice(Ui.Paragraph($"Project not found. No project with id `{projectId}` in the current scan.", OnyxTheme.TextDimBrush));
            notice.Margin = new Thickness(0, 16, 0, 22);
            page.Children.Add(notice);
            return page;
        }

        var daily = project?.Daily ?? report.Daily;
        var from = HeatmapFigure.EarliestActiveDate(daily);
        // Opens in the measure it was expanded from, and switches here too, as
        // the strip does (the switch was left behind on the overview until 0.21.0).
        var measure = tokens;
        var card = OnyxRedrawable.Of((redraw, _) =>
        {
            UIElement body = from is null
                ? Ui.Text("No dated activity found.", TextStyle.Small, 400, OnyxTheme.TextFaintBrush)
                : HeatmapFigure.Expanded(report, daily, $"since {Format.DateStamp(from)}", measure);
            var title = OverviewPage.ActivityTitle(measure);
            var swap = Parts.MeasureSwitch(measure, t =>
            {
                measure = t;
                redraw();
            }, "daily activity");
            return Ui.Panel(project is null ? title : $"{title} · {project.Name}", null, OnyxSwitch.Aside(swap), body, titleIsPage: true);
        });
        card.Margin = new Thickness(0, 16, 0, 22);
        page.Children.Add(card);
        return Placeholder.Real(data.Report) is null ? Skeleton.Apply(page) : page;
    }
}
