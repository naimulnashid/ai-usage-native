using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsageApp.Theme;
using UsageCore.Model;
using UsageCore.Parsing;
using UsageCore.View;

namespace UsageApp.Charting;

/// <summary>
/// The heat maps both pages use, on Onyx's <see cref="Heatmap"/> and
/// <see cref="HeatmapView"/>: one block on a card, every block from the
/// earliest day on the expanded page, then the legend row. One by spend, one
/// by tokens: rates fall over time, so spend alone understates later use.
/// </summary>
/// <remarks>
/// Spend goes in as whole cents, the long Onyx's arithmetic takes; tokens go
/// in as they are (the headline's total, cache reads included). Every day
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

    /// <summary>A day's value as the heat map counts it: whole cents, or tokens.</summary>
    private static long Value(DailyEntry day, bool tokens) =>
        tokens ? day.Combined.TotalTokens : (long)Math.Round(day.Combined.CostUsd * 100);

    private static List<(string Date, long Total)> Values(IReadOnlyList<DailyEntry> daily, DateOnly today, bool tokens)
    {
        if (EarliestActiveDate(daily) is not { } first) return [];
        var byDate = daily.Where(d => Dates.IsDayKey(d.Date)).ToDictionary(d => d.Date, d => Value(d, tokens));
        var days = new List<(string, long)>();
        for (var day = Dates.ToDate(first); day <= today; day = day.AddDays(1))
        {
            var key = Dates.ToKey(day);
            days.Add((key, byDate.GetValueOrDefault(key)));
        }
        return days;
    }

    private static string Usd(long cents) => Format.Usd(cents / 100.0);

    private static string Tokens(long tokens) => $"{Format.Tokens(tokens)} tokens";

    private static Func<long, string> Formatter(bool tokens) => tokens ? Tokens : Usd;

    /// <summary>The card: the last six months, with Expand in the legend row.</summary>
    public static StackPanel Recent(UsageReport report, IReadOnlyList<DailyEntry> daily, UIElement expand, bool tokens = false)
    {
        var today = Today(report);
        var first = FirstDay(report.Settings.WeekStartsOn);
        var format = Formatter(tokens);
        var block = Heatmap.Recent(Values(daily, today, tokens), today, first);
        var root = new StackPanel();
        var key = new HeatmapKey([block], block.Peak, format);
        root.Children.Add(new HeatmapView(block, key, Format.DateLong, first, details: Details(daily, tokens), today: today));
        root.Children.Add(HeatmapView.Legend(key, Summary(format(block.Total), block.ActiveDays, "in the last 6 months"), expand));
        return root;
    }

    /// <summary>The expanded page: full blocks back to the earliest day, oldest first, on one scale.</summary>
    public static StackPanel Expanded(UsageReport report, IReadOnlyList<DailyEntry> daily, string since, bool tokens = false)
    {
        var today = Today(report);
        var first = FirstDay(report.Settings.WeekStartsOn);
        var format = Formatter(tokens);
        var blocks = Heatmap.Expanded(Values(daily, today, tokens), today, first);
        var key = new HeatmapKey(blocks, blocks.Max(b => b.Peak), format);
        var details = Details(daily, tokens);
        var root = new StackPanel();
        for (var i = 0; i < blocks.Count; i++)
        {
            var holder = new StackPanel { Margin = new Thickness(0, i == 0 ? 0 : OnyxMetrics.Space4, 0, 0) };
            var label = Ui.Text($"{Heatmap.BlockLabel(blocks[i])} · {format(blocks[i].Total)}", TextStyle.Small, 560, OnyxTheme.TextDimBrush, numeric: true);
            label.Margin = new Thickness(7, 0, 0, 0);
            holder.Children.Add(label);
            holder.Children.Add(new HeatmapView(blocks[i], key, Format.DateLong, first, details: details, today: today));
            root.Children.Add(holder);
        }
        root.Children.Add(HeatmapView.Legend(key, Summary(format(blocks.Sum(b => b.Total)), blocks.Sum(b => b.ActiveDays), since)));
        return root;
    }

    /// <summary>Under a day's figure: the other measure, and the model most of the shown one went to.</summary>
    private static Func<string, TooltipDetail?> Details(IReadOnlyList<DailyEntry> daily, bool tokens)
    {
        var byDate = daily.Where(d => Dates.IsDayKey(d.Date)).ToDictionary(d => d.Date);
        return iso =>
        {
            if (!byDate.TryGetValue(iso, out var day) || !DayRanges.IsActive(day)) return null;
            List<TooltipRow> rows = [tokens ? new("Cost", Format.Usd(day.Combined.CostUsd)) : new("Tokens", Format.Tokens(day.Combined.TotalTokens))];
            double Of(UsageCell cell) => tokens ? cell.TotalTokens : cell.CostUsd;
            if (Of(day.Combined) > 0 && day.PerModel.Count > 0)
            {
                var top = day.PerModel.OrderByDescending(m => Of(m.Value)).ThenBy(m => m.Key, StringComparer.Ordinal).First();
                rows.Add(new(Format.Model(top.Key), tokens ? Format.Tokens(top.Value.TotalTokens) : Format.Usd(top.Value.CostUsd),
                    Charts.FormatShare(Charts.ShareOf(Of(top.Value), Of(day.Combined)))));
            }
            return new TooltipDetail(rows);
        };
    }

    private static string Summary(string total, int days, string suffix) =>
        $"{total} across {days} active {(days == 1 ? "day" : "days")} {suffix}";
}
