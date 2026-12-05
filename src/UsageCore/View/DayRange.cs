using UsageCore.Model;
using UsageCore.Parsing;

namespace UsageCore.View;

public enum DayRange
{
    Last30,
    Last60,
    /// <summary>Daily spend by project only: projects change over months, models over weeks.</summary>
    Last90,
    All,
}

/// <summary>
/// The stacked charts' date windows: the last 30 days (the default), the last
/// 60, or everything on record.
/// </summary>
/// <remarks>
/// A window is calendar days ending on the report's own "today", not the last
/// N days that happen to hold data: "Last 30 days" is always 30 columns, and an
/// idle day is an empty column. A project untouched this month shows an empty
/// window rather than borrowing the label for an older stretch.
/// </remarks>
public static class DayRanges
{
    public static string Label(DayRange range) => range switch
    {
        DayRange.Last30 => "Last 30 days",
        DayRange.Last60 => "Last 60 days",
        DayRange.Last90 => "Last 90 days",
        _ => "All days",
    };

    /// <summary>The report's today, in the offset the parser bucketed days with - never the clock.</summary>
    public static string Today(UsageReport report) =>
        Dates.LocalDate(report.GeneratedAt.ToUnixTimeMilliseconds(), report.Settings.LocalUtcOffsetHours);

    /// <summary>
    /// The days a chart shows, oldest first. A window is filled, one entry per
    /// calendar day; the undated bucket is not a day and appears in All only.
    /// </summary>
    public static List<DailyEntry> DaysIn(IReadOnlyList<DailyEntry> daily, DayRange range, string today)
    {
        if (range == DayRange.All || !Dates.IsDayKey(today)) return daily.ToList();
        var byDate = daily.ToDictionary(d => d.Date, StringComparer.Ordinal);
        var end = Dates.ToDate(today);
        var count = range switch { DayRange.Last30 => 30, DayRange.Last60 => 60, _ => 90 };
        var days = new List<DailyEntry>(count);
        for (var i = count - 1; i >= 0; i--)
        {
            var key = Dates.ToKey(end.AddDays(-i));
            days.Add(byDate.TryGetValue(key, out var entry) ? entry : new DailyEntry { Date = key });
        }
        return days;
    }

    public static bool IsActive(DailyEntry entry) =>
        entry.Combined.TotalTokens > 0 || entry.Combined.CostUsd > 0 || entry.Combined.Messages > 0;

    public static string? LastActiveDate(IReadOnlyList<DailyEntry> daily)
    {
        for (var i = daily.Count - 1; i >= 0; i--)
        {
            if (Dates.IsDayKey(daily[i].Date) && IsActive(daily[i])) return daily[i].Date;
        }
        return null;
    }

    /// <summary>
    /// Per-model and combined totals over the days shown. A legend beside a
    /// window must describe the window: all-time shares next to thirty columns
    /// would be two denominators on one panel.
    /// </summary>
    public static UsageBucket Sum(IEnumerable<DailyEntry> days)
    {
        var perModel = new Dictionary<string, UsageCell>(StringComparer.Ordinal);
        var combined = new UsageCell();
        foreach (var day in days)
        {
            combined.AddCell(day.Combined);
            foreach (var (model, cell) in day.PerModel)
            {
                if (!perModel.TryGetValue(model, out var target))
                {
                    target = new UsageCell();
                    perModel[model] = target;
                }
                target.AddCell(cell);
            }
        }
        return new UsageBucket { PerModel = perModel, Combined = combined };
    }

    /// <summary>
    /// Runtime in hours for every calendar day of a window, for the weekday
    /// chart. An idle day inside the history is a real zero; a day before
    /// <paramref name="earliest"/> (the first day the history covers) is not
    /// recorded, so it is null and the weekday average leaves it out. "All
    /// days" runs from the first dated day to today. The undated bucket is not
    /// a day.
    /// </summary>
    public static List<DayPoint> RuntimeHours(IReadOnlyList<DailyEntry> daily, DayRange range, string today, string? earliest) =>
        [.. RuntimeDays(daily, range, today, earliest).Select(d => new DayPoint(d.Date, d.Recorded ? d.Cell?.RuntimeSeconds / 3600 ?? 0 : null))];

    /// <summary>
    /// The same window, each day's runtime by local hour in hours, for the
    /// time-of-day chart. A day whose hours are not known (archived before
    /// they were recorded) is null, like a day before the history: it is left
    /// out of the average rather than counted as a quiet day.
    /// </summary>
    public static List<HourDay> RuntimeHourDays(IReadOnlyList<DailyEntry> daily, DayRange range, string today, string? earliest) =>
        [.. RuntimeDays(daily, range, today, earliest).Select(d => new HourDay(d.Date,
            !d.Recorded ? null
            : d.Cell is null || d.Cell.RuntimeSeconds == 0 ? new double[24]
            : d.Cell.RuntimeByHour is { } hours ? [.. hours.Select(s => s / 3600)]
            : null))];

    /// <summary>Every calendar day of a window: recorded or not, and its combined cell when it has one.</summary>
    private static List<(string Date, bool Recorded, UsageCell? Cell)> RuntimeDays(IReadOnlyList<DailyEntry> daily, DayRange range, string today, string? earliest)
    {
        if (!Dates.IsDayKey(today)) return [];
        var byDate = new Dictionary<string, UsageCell>(StringComparer.Ordinal);
        foreach (var d in daily)
            if (Dates.IsDayKey(d.Date)) byDate[d.Date] = d.Combined;
        var end = Dates.ToDate(today);
        DateOnly start;
        if (range == DayRange.All)
        {
            var first = byDate.Keys.Order(StringComparer.Ordinal).FirstOrDefault();
            if (first is null) return [];
            start = Dates.ToDate(first);
        }
        else start = end.AddDays(-((range switch { DayRange.Last30 => 30, DayRange.Last60 => 60, _ => 90 }) - 1));
        DateOnly? floor = earliest is not null && Dates.IsDayKey(earliest) ? Dates.ToDate(earliest) : null;
        var days = new List<(string, bool, UsageCell?)>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            var key = Dates.ToKey(day);
            days.Add((key, floor is not { } f || day >= f, byDate.GetValueOrDefault(key)));
        }
        return days;
    }
}
