using UsageCore;
using UsageCore.Model;
using UsageCore.View;

namespace UsageApp.State;

/// <summary>The tray tooltip's status lines: today's spend, one line per agent.</summary>
public static class TrayLines
{
    /// <summary>
    /// "Claude Code today: $12.34", an agent's tooltip line, all worded alike
    /// by the owner's choice (2026-10-28); Codex's used to add "(API-equiv.)".
    /// Null when the agent has nothing to show.
    /// </summary>
    public static string? Line(ProviderMeta meta, UsageReport report)
    {
        if (ReportState.IsEmpty(report)) return null;
        var today = DayRanges.Today(report);
        var cost = report.Daily.FirstOrDefault(d => d.Date == today)?.Combined.CostUsd ?? 0;
        return $"{meta.Label} today: {Format.Usd(cost)}";
    }

    /// <summary>The agents' lines, in the agents' own order.</summary>
    public static string[] InOrder(IReadOnlyDictionary<ProviderId, string> lines) =>
        [.. Providers.All.Where(m => lines.ContainsKey(m.Id)).Select(m => lines[m.Id])];
}
