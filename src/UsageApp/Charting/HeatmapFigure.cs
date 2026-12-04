using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.Theme;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;

namespace UsageApp.Charting;

/// <summary>
/// The heat map both pages use, on Onyx's <see cref="Heatmap"/> and
/// <see cref="HeatmapView"/>: one block on a card, every block from the
/// earliest day on the expanded page, then the legend row.
/// </summary>
/// <remarks>
/// Spend goes in as whole cents, the long Onyx's arithmetic takes. Every day
/// from the first active one to today is recorded, a zero where nothing ran:
/// an agent writes a transcript whenever it is used, so a day without one is
/// a quiet day, not a gap. Days before that are "no data".
/// </remarks>
public static class HeatmapFigure
{
    public static DayOfWeek FirstDay(WeekStart start) => start switch
    {
        WeekStart.Sunday => DayOfWeek.Sunday,
        WeekStart.Saturday => DayOfWeek.Saturday,
        _ => DayOfWeek.Monday,
    };

    public static DateOnly Today(UsageReport report) => Dates.ToDate(DayRanges.Today(report));

    public static string? EarliestActiveDate(IEnumerable<DailyEntry> daily) =>
        daily.Where(d => Dates.IsDayKey(d.Date) && DayRanges.IsActive(d)).Select(d => d.Date).Order(StringComparer.Ordinal).FirstOrDefault();

    private static List<(string Date, long Total)> Cents(IReadOnlyList<DailyEntry> daily, DateOnly today)
    {
        if (EarliestActiveDate(daily) is not { } first) return [];
        var byDate = daily.Where(d => Dates.IsDayKey(d.Date)).ToDictionary(d => d.Date, d => d.Combined.CostUsd);
        var days = new List<(string, long)>();
        for (var day = Dates.ToDate(first); day <= today; day = day.AddDays(1))
        {
            var key = Dates.ToKey(day);
            days.Add((key, (long)Math.Round(byDate.GetValueOrDefault(key) * 100)));
        }
        return days;
    }

    private static string Usd(long cents) => Format.Usd(cents / 100.0);

    /// <summary>The card: the last six months, with Expand in the legend row.</summary>
    public static StackPanel Recent(UsageReport report, IReadOnlyList<DailyEntry> daily, UIElement expand)
    {
        var today = Today(report);
        var first = FirstDay(report.Settings.WeekStartsOn);
        var block = Heatmap.Recent(Cents(daily, today), today, first);
        var root = new StackPanel();
        root.Children.Add(new HeatmapView(block, block.Peak, Usd, Format.DateLong, first));
        root.Children.Add(HeatmapView.Legend(Summary(block.Total, block.ActiveDays, "in the last 6 months"), expand));
        return root;
    }

    /// <summary>The expanded page: every block from the earliest day, oldest first, on one scale.</summary>
    public static StackPanel Expanded(UsageReport report, IReadOnlyList<DailyEntry> daily, string since)
    {
        var today = Today(report);
        var first = FirstDay(report.Settings.WeekStartsOn);
        var blocks = Heatmap.Expanded(Cents(daily, today), today, first);
        var peak = blocks.Max(b => b.Peak);
        var root = new StackPanel();
        for (var i = 0; i < blocks.Count; i++)
        {
            var holder = new StackPanel { Margin = new Thickness(0, i == 0 ? 0 : OnyxMetrics.Space4, 0, 0) };
            var label = Ui.Text($"{Heatmap.BlockLabel(blocks[i])} · {Usd(blocks[i].Total)}", TextStyle.Small, 560, OnyxTheme.TextDimBrush, numeric: true);
            label.Margin = new Thickness(7, 0, 0, 0);
            holder.Children.Add(label);
            holder.Children.Add(new HeatmapView(blocks[i], peak, Usd, Format.DateLong, first));
            root.Children.Add(holder);
        }
        root.Children.Add(HeatmapView.Legend(Summary(blocks.Sum(b => b.Total), blocks.Sum(b => b.ActiveDays), since)));
        return root;
    }

    private static string Summary(long cents, int days, string suffix) =>
        $"{Usd(cents)} across {days} active {(days == 1 ? "day" : "days")} {suffix}";
}
