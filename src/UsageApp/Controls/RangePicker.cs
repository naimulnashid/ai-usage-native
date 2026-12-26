using UsageCore.View;

namespace UsageApp.Controls;

/// <summary>
/// The range picker in a daily chart's panel head: Last 30 days (the
/// default), Last 60 days, All days. One per chart - a control inside a panel
/// changes that panel only. Every page load starts at 30 days.
/// </summary>
public static class RangePicker
{
    /// <summary>The per-model charts' choices.</summary>
    public static readonly DayRange[] ModelRanges = [DayRange.Last30, DayRange.Last60, DayRange.All];

    /// <summary>Daily spend by project's: a quarter rather than two months, since projects move slower than models.</summary>
    public static readonly DayRange[] ProjectRanges = [DayRange.Last30, DayRange.Last90, DayRange.All];

    public static OnyxPicker Create(string automationName, Action<DayRange> onChange, DayRange initial = DayRange.Last30, DayRange[]? options = null)
    {
        options ??= ModelRanges;
        return new OnyxPicker(automationName, [.. options.Select(DayRanges.Label)], Array.IndexOf(options, initial), i => onChange(options[i]));
    }
}
