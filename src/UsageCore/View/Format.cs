using System.Globalization;
using UsageCore.Parsing;

namespace UsageCore.View;

/// <summary>Display formatting. Everything is en-US, as the rest of the UI is.</summary>
public static class Format
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    public static string Usd(double value, bool compact = false)
    {
        if (compact && Math.Abs(value) >= 1000) return $"${(value / 1000).ToString("0.0", En)}k";
        return "$" + value.ToString("#,0.00", En);
    }

    /// <summary>An axis tick: "$0", "$1.50", "$1.2k"; no cents that carry nothing.</summary>
    public static string UsdTick(double value) =>
        Math.Abs(value) >= 1000 ? Usd(value, compact: true) : "$" + value.ToString("#,0.##", En);

    public static string Tokens(double value)
    {
        if (value >= 1_000_000_000) return (value / 1_000_000_000).ToString("0.00", En) + "B";
        if (value >= 1_000_000) return (value / 1_000_000).ToString("0.00", En) + "M";
        if (value >= 1_000) return (value / 1_000).ToString("0.0", En) + "K";
        return value.ToString("#,0", En);
    }

    /// <summary>An axis tick: "500M", "1B", "2.5M"; ticks are round, so no trailing zeros.</summary>
    public static string TokensTick(double value)
    {
        if (value >= 1_000_000_000) return (value / 1_000_000_000).ToString("0.##", En) + "B";
        if (value >= 1_000_000) return (value / 1_000_000).ToString("0.##", En) + "M";
        if (value >= 1_000) return (value / 1_000).ToString("0.##", En) + "K";
        return value.ToString("#,0", En);
    }

    public static string Duration(double seconds)
    {
        if (seconds <= 0) return "0m";
        var h = (long)(seconds / 3600);
        var m = (long)(seconds % 3600 / 60);
        if (h > 0) return m > 0 ? $"{h}h {m}m" : $"{h}h";
        var s = (long)(seconds % 60);
        return m > 0 ? $"{m}m" : $"{s}s";
    }

    public static string Count(double value) => value.ToString("#,0", En);

    public static string Percent(double share) =>
        share <= 0 ? "0%" : share < 0.001 ? "<0.1%" : (share * 100).ToString(share < 0.1 ? "0.0" : "0", En) + "%";

    /// <summary>"19 Aug": a chart axis.</summary>
    public static string DateShort(string key) =>
        Dates.IsDayKey(key) ? $"{Dates.ToDate(key).Day} {Months[Dates.ToDate(key).Month - 1]}" : key;

    /// <summary>"Tuesday, 19 August 2026": a tooltip or a heading.</summary>
    public static string DateLong(string key) =>
        Dates.IsDayKey(key) ? Dates.ToDate(key).ToString("dddd, d MMMM yyyy", En) : key;

    /// <summary>"19 Aug 2026": a date inside a sentence.</summary>
    public static string DateStamp(string key) =>
        Dates.IsDayKey(key) ? $"{Dates.ToDate(key).Day} {Months[Dates.ToDate(key).Month - 1]} {key[..4]}" : key;

    /// <summary>15 to "15:00". Hours are already in the configured offset; times are 24-hour everywhere.</summary>
    public static string Hour(int? hour) => hour is { } h ? $"{h:00}:00" : "—";

    public static string ClockTime(DateTimeOffset time) => time.ToLocalTime().ToString("HH:mm", En);

    /// <summary>
    /// The names given to models in the app's Model prices table, for the agent
    /// on screen. Set by the app with the agent and after each rename; null in
    /// the CLI, which prints the built-in names.
    /// </summary>
    public static IReadOnlyDictionary<string, string>? ModelNames { get; set; }

    /// <summary>A model for display only: the name given to it, else <see cref="DefaultModel"/>.</summary>
    public static string Model(string model) =>
        ModelNames is not null && ModelNames.TryGetValue(model, out var own) ? own : DefaultModel(model);

    /// <summary>
    /// A model's built-in display name. Claude models lose the redundant prefix;
    /// Codex and Antigravity strings are not readable that way, so they come from a table.
    /// </summary>
    public static string DefaultModel(string model)
    {
        if (model == "<synthetic>") return "synthetic";
        return ModelColors.DisplayName(model) ?? (model.StartsWith("claude-", StringComparison.Ordinal) ? model[7..] : model);
    }
}
